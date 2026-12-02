-- NickGenBot: міграція для нових функцій.
-- Безпечно запускати повторно (усе через IF NOT EXISTS / CREATE OR REPLACE).
-- Нічого не чіпає в твоїх наявних таблицях і функціях (get_credits, add_purchase, try_consume, refund_set),
-- але щоденний набір викликає твою add_purchase(p_user, p_charge, p_stars, p_sets) зі stars = 0.
-- Якщо в add_purchase є перевірка stars > 0, прибери її або напиши мені.

-- ───────────── Користувачі (мова, блокування, розсилка, /stats) ─────────────
create table if not exists public.bot_users (
  user_id    bigint primary key,
  lang       text not null default 'uk' check (lang in ('uk', 'en')),
  blocked    boolean not null default false,
  first_seen timestamptz not null default now(),
  last_seen  timestamptz not null default now()
);
create index if not exists bot_users_last_seen_idx on public.bot_users (last_seen);

-- ───────────── Лічильники використання (популярні стилі/функції) ─────────────
create table if not exists public.usage_stats (
  day  date   not null default current_date,
  key  text   not null,
  hits bigint not null default 0,
  primary key (day, key)
);

-- ───────────── Журнал оплат Stars (для /stats і /refund) ─────────────
create table if not exists public.star_payments (
  charge_id   text primary key,
  user_id     bigint not null,
  pack        text,
  stars       int    not null,
  sets        int    not null,
  created_at  timestamptz not null default now(),
  refunded_at timestamptz
);
create index if not exists star_payments_created_idx on public.star_payments (created_at desc);

-- ───────────── Щоденний набір ─────────────
create table if not exists public.daily_claims (
  user_id    bigint primary key,
  last_claim date   not null,
  streak     int    not null default 1,
  total      int    not null default 1
);

-- Пул щоденних подарунків: кожному раз на добу випадає випадковий (шанс = weight / сума ваг)
create table if not exists public.daily_rewards (
  sets   int primary key check (sets between 1 and 50),
  weight int not null check (weight >= 0)
);
insert into public.daily_rewards (sets, weight) values (1, 70), (2, 25), (3, 5) on conflict do nothing;
alter table public.daily_rewards enable row level security;

-- ───────────── Моніторинг юзернеймів ─────────────
create table if not exists public.watchlist (
  user_id      bigint not null,
  username     text   not null,
  created_at   timestamptz not null default now(),
  last_checked timestamptz,
  primary key (user_id, username)
);
create index if not exists watchlist_username_idx on public.watchlist (username);

-- RLS: бот ходить через service key (він RLS обходить), а анонімний ключ нічого не побачить
alter table public.bot_users     enable row level security;
alter table public.usage_stats   enable row level security;
alter table public.star_payments enable row level security;
alter table public.daily_claims  enable row level security;
alter table public.watchlist     enable row level security;

-- ═════════════ Функції ═════════════

create or replace function public.touch_user(p_user bigint, p_default_lang text)
returns text language plpgsql security definer set search_path = public as $$
declare v_lang text;
begin
  insert into bot_users (user_id, lang)
  values (p_user, case when p_default_lang = 'en' then 'en' else 'uk' end)
  on conflict (user_id) do update set last_seen = now(), blocked = false
  returning lang into v_lang;
  return v_lang;
end $$;

create or replace function public.set_lang(p_user bigint, p_lang text)
returns boolean language plpgsql security definer set search_path = public as $$
begin
  insert into bot_users (user_id, lang) values (p_user, case when p_lang = 'en' then 'en' else 'uk' end)
  on conflict (user_id) do update set lang = excluded.lang;
  return true;
end $$;

create or replace function public.mark_blocked(p_user bigint)
returns boolean language plpgsql security definer set search_path = public as $$
begin
  update bot_users set blocked = true where user_id = p_user;
  return true;
end $$;

create or replace function public.hit(p_key text)
returns boolean language plpgsql security definer set search_path = public as $$
begin
  insert into usage_stats (day, key, hits) values (current_date, left(p_key, 64), 1)
  on conflict (day, key) do update set hits = usage_stats.hits + 1;
  return true;
end $$;

-- Оплати
create or replace function public.log_payment(p_user bigint, p_charge text, p_pack text, p_stars int, p_sets int)
returns boolean language plpgsql security definer set search_path = public as $$
begin
  insert into star_payments (charge_id, user_id, pack, stars, sets)
  values (p_charge, p_user, p_pack, p_stars, p_sets)
  on conflict (charge_id) do nothing;
  return found;
end $$;

-- Атомарно позначає платіж як повернений (другий виклик нічого не зробить)
create or replace function public.refund_mark(p_charge text)
returns jsonb language plpgsql security definer set search_path = public as $$
declare r star_payments;
begin
  update star_payments set refunded_at = now()
  where charge_id = p_charge and refunded_at is null
  returning * into r;

  if found then
    return jsonb_build_object('ok', true, 'user_id', r.user_id, 'sets', r.sets, 'stars', r.stars);
  end if;

  if exists (select 1 from star_payments where charge_id = p_charge) then
    return jsonb_build_object('ok', false, 'reason', 'already_refunded');
  end if;
  return jsonb_build_object('ok', false, 'reason', 'not_found');
end $$;

create or replace function public.refund_unmark(p_charge text)
returns boolean language plpgsql security definer set search_path = public as $$
begin
  update star_payments set refunded_at = null where charge_id = p_charge;
  return true;
end $$;

create or replace function public.recent_payments(p_limit int)
returns jsonb language sql security definer set search_path = public as $$
  select coalesce(jsonb_agg(t), '[]'::jsonb) from (
    select charge_id, user_id, stars, sets, created_at, refunded_at is not null as refunded
    from star_payments order by created_at desc limit greatest(1, least(p_limit, 30))
  ) t;
$$;

-- Щоденний набір: раз на добу (за київським часом), кожен 7-й день стріку дає +1 бонусний
create or replace function public.claim_daily(p_user bigint)
returns jsonb language plpgsql security definer set search_path = public as $$
declare
  v_now    timestamp := now() at time zone 'Europe/Kiev';
  v_today  date := (now() at time zone 'Europe/Kiev')::date;
  v_row    daily_claims;
  v_streak int;
  v_sets   int;
  v_left   int := extract(epoch from (date_trunc('day', now() at time zone 'Europe/Kiev') + interval '1 day') - (now() at time zone 'Europe/Kiev'))::int;
  v_added  boolean;
begin
  select * into v_row from daily_claims where user_id = p_user;

  if found and v_row.last_claim = v_today then
    return jsonb_build_object('ok', false, 'streak', v_row.streak, 'seconds_left', v_left);
  end if;

  if found and v_row.last_claim = v_today - 1 then v_streak := v_row.streak + 1; else v_streak := 1; end if;
  -- випадковий подарунок із пулу daily_rewards (якщо пул порожній — 1 набір)
  select r.sets into v_sets from (
    select sets, sum(weight) over (order by sets) as cum, sum(weight) over () as total
    from daily_rewards where weight > 0
  ) r
  where r.cum > floor(random() * r.total)
  order by r.sets limit 1;
  v_sets := coalesce(v_sets, 1);

  -- кожен 7-й день поспіль — ще +1 набір
  if v_streak % 7 = 0 then v_sets := v_sets + 1; end if;

  -- charge_id унікальний на користувача й добу, тож подвійне нарахування неможливе навіть при гонці
  v_added := public.add_purchase(
    p_user   => p_user,
    p_charge => 'daily:' || p_user || ':' || v_today,
    p_stars  => 0,
    p_sets   => v_sets);

  if not v_added then
    return jsonb_build_object('ok', false, 'streak', coalesce(v_row.streak, 1), 'seconds_left', v_left);
  end if;

  insert into daily_claims (user_id, last_claim, streak, total) values (p_user, v_today, v_streak, 1)
  on conflict (user_id) do update
    set last_claim = excluded.last_claim, streak = excluded.streak, total = daily_claims.total + 1;

  return jsonb_build_object('ok', true, 'streak', v_streak, 'sets', v_sets, 'seconds_left', v_left);
end $$;

create or replace function public.gifts_list()
returns jsonb language sql security definer set search_path = public as $$
  select coalesce(jsonb_agg(jsonb_build_object('sets', sets, 'weight', weight) order by sets), '[]'::jsonb)
  from daily_rewards where weight > 0;
$$;

create or replace function public.gift_set(p_sets int, p_weight int)
returns boolean language plpgsql security definer set search_path = public as $$
begin
  if p_weight <= 0 then
    delete from daily_rewards where sets = p_sets;
  else
    insert into daily_rewards (sets, weight) values (p_sets, p_weight)
    on conflict (sets) do update set weight = excluded.weight;
  end if;
  return true;
end $$;

-- Моніторинг
create or replace function public.watch_add(p_user bigint, p_name text)
returns text language plpgsql security definer set search_path = public as $$
begin
  if exists (select 1 from watchlist where user_id = p_user and username = p_name) then
    return 'exists';
  end if;
  if (select count(*) from watchlist where user_id = p_user) >= 10 then
    return 'limit';
  end if;
  insert into watchlist (user_id, username) values (p_user, p_name) on conflict do nothing;
  return 'ok';
end $$;

create or replace function public.watch_remove(p_user bigint, p_name text)
returns boolean language plpgsql security definer set search_path = public as $$
begin
  delete from watchlist where user_id = p_user and username = p_name;
  return found;
end $$;

create or replace function public.watch_list(p_user bigint)
returns text[] language sql security definer set search_path = public as $$
  select coalesce(array_agg(username order by created_at), '{}') from watchlist where user_id = p_user;
$$;

-- Віддає p_limit імен, які перевірялись найдавніше, і одразу позначає їх перевіреними (ротація)
create or replace function public.watch_names(p_limit int)
returns text[] language plpgsql security definer set search_path = public as $$
declare v text[];
begin
  select coalesce(array_agg(username), '{}') into v from (
    select username from watchlist
    group by username
    order by min(coalesce(last_checked, 'epoch'::timestamptz)) asc
    limit greatest(1, p_limit)
  ) s;
  update watchlist set last_checked = now() where username = any (v);
  return v;
end $$;

-- Видаляє імʼя з усіх списків і повертає, кому надіслати сповіщення
create or replace function public.watch_pop(p_name text)
returns bigint[] language plpgsql security definer set search_path = public as $$
declare v bigint[];
begin
  with d as (delete from watchlist where username = p_name returning user_id)
  select coalesce(array_agg(user_id), '{}') into v from d;
  return v;
end $$;

-- Розсилка
create or replace function public.broadcast_count()
returns bigint language sql security definer set search_path = public as $$
  select count(*) from bot_users where not blocked;
$$;

create or replace function public.broadcast_targets(p_after bigint, p_limit int)
returns bigint[] language sql security definer set search_path = public as $$
  select coalesce(array_agg(user_id), '{}') from (
    select user_id from bot_users where not blocked and user_id > p_after order by user_id limit greatest(1, p_limit)
  ) s;
$$;

-- /stats
create or replace function public.get_stats()
returns jsonb language sql security definer set search_path = public as $$
  select jsonb_build_object(
    'users',        (select count(*) from bot_users),
    'new_24h',      (select count(*) from bot_users where first_seen > now() - interval '24 hours'),
    'new_7d',       (select count(*) from bot_users where first_seen > now() - interval '7 days'),
    'active_24h',   (select count(*) from bot_users where last_seen > now() - interval '24 hours'),
    'blocked',      (select count(*) from bot_users where blocked),
    'en_users',     (select count(*) from bot_users where lang = 'en'),
    'pay_count',    (select count(*) from star_payments where refunded_at is null),
    'pay_stars',    (select coalesce(sum(stars), 0) from star_payments where refunded_at is null),
    'pay_stars_24h',(select coalesce(sum(stars), 0) from star_payments where refunded_at is null and created_at > now() - interval '24 hours'),
    'pay_stars_7d', (select coalesce(sum(stars), 0) from star_payments where refunded_at is null and created_at > now() - interval '7 days'),
    'buyers',       (select count(distinct user_id) from star_payments where refunded_at is null),
    'refunds',      (select count(*) from star_payments where refunded_at is not null),
    'refund_stars', (select coalesce(sum(stars), 0) from star_payments where refunded_at is not null),
    'daily_today',  (select count(*) from daily_claims where last_claim = (now() at time zone 'Europe/Kiev')::date),
    'watch_rows',   (select count(*) from watchlist),
    'watch_names',  (select count(distinct username) from watchlist),
    'styles',       (select coalesce(jsonb_agg(jsonb_build_object('key', k, 'hits', h) order by h desc), '[]'::jsonb) from (
                       select key as k, sum(hits) as h from usage_stats
                       where key like 'style:%' and day >= current_date - 6
                       group by key order by sum(hits) desc limit 6) s),
    'features',     (select coalesce(jsonb_agg(jsonb_build_object('key', k, 'hits', h) order by h desc), '[]'::jsonb) from (
                       select key as k, sum(hits) as h from usage_stats
                       where key like 'feat:%' and day >= current_date - 6
                       group by key order by sum(hits) desc limit 12) f)
  );
$$;

-- Функції доступні лише боту (service_role), але не анонімному ключу
do $$
declare f record;
begin
  for f in
    select p.oid::regprocedure as sig
    from pg_proc p join pg_namespace n on n.oid = p.pronamespace
    where n.nspname = 'public' and p.proname in (
      'touch_user', 'set_lang', 'mark_blocked', 'hit', 'log_payment', 'refund_mark', 'refund_unmark',
      'recent_payments', 'claim_daily', 'gifts_list', 'gift_set', 'watch_add', 'watch_remove', 'watch_list', 'watch_names',
      'watch_pop', 'broadcast_count', 'broadcast_targets', 'get_stats')
  loop
    execute format('revoke all on function %s from public, anon, authenticated', f.sig);
    execute format('grant execute on function %s to service_role', f.sig);
  end loop;
end $$;
