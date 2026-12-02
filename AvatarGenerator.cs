using System.Net.Http.Headers;

namespace NickGenBot;

public enum AvatarStyle { Auto, Anime, Pixel, ThreeD, Cartoon, Realistic, Logo }

public sealed class AvatarException(string message) : Exception(message);

/// <summary>
/// Генерація аватарів за текстовим описом через Pollinations (gen.pollinations.ai).
/// Змінні середовища:
///   POLLINATIONS_API_KEY — ключ з enter.pollinations.ai (бажано задати, без нього API може відмовляти);
///   AVATAR_API_URL       — базова адреса (за замовчуванням https://gen.pollinations.ai/image);
///   AVATAR_MODEL         — модель (за замовчуванням flux).
/// </summary>
public static class AvatarGenerator
{
    public const int MaxPromptLength = 200;

    private const string DefaultUrl = "https://gen.pollinations.ai/image";

    private static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
{
    var http = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };

    var key = Environment.GetEnvironmentVariable("POLLINATIONS_API_KEY");
    if (string.IsNullOrWhiteSpace(key))
        key = "sk_iutEaD5iyBFHBsxnFrYXIhNY3wEFQzYG"; // запасний варіант, якщо змінної середовища немає

    if (!string.IsNullOrWhiteSpace(key))
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key.Trim());
    return http;
}

    private static string Suffix(AvatarStyle style) => style switch
    {
        AvatarStyle.Anime => "anime style avatar, vibrant colors, clean lineart, centered portrait",
        AvatarStyle.Pixel => "pixel art avatar, 16-bit, crisp pixels, centered portrait",
        AvatarStyle.ThreeD => "stylized 3D render avatar, soft studio lighting, smooth materials, centered portrait",
        AvatarStyle.Cartoon => "flat cartoon illustration avatar, bold outlines, centered portrait",
        AvatarStyle.Realistic => "photorealistic portrait, studio lighting, sharp focus, centered",
        AvatarStyle.Logo => "minimalist vector logo, modern flat emblem, simple geometric shapes, no people, no faces, clean solid background, centered, brand identity",
        _ => "", // «Авто»: нічого не дописуємо, картинка робиться точно під опис
    };

    public static async Task<byte[]> GenerateAsync(string description, AvatarStyle style, CancellationToken ct)
    {
        var suffix = Suffix(style);
        var prompt = suffix.Length == 0 ? description.Trim() : $"{description.Trim()}, {suffix}";
        var baseUrl = (Environment.GetEnvironmentVariable("AVATAR_API_URL") ?? DefaultUrl).TrimEnd('/');
        var model = Environment.GetEnvironmentVariable("AVATAR_MODEL") ?? "flux";

        var lastError = "невідомо";

        for (var attempt = 1; attempt <= 2; attempt++)
        {
            // Новий seed на кожну спробу, щоб «Ще варіант» давав інший результат
            var seed = Random.Shared.Next(1, 1_000_000);
            var url = $"{baseUrl}/{Uri.EscapeDataString(prompt)}" +
                      $"?model={Uri.EscapeDataString(model)}&width=1024&height=1024&seed={seed}&nologo=true&safe=true";

            try
            {
                using var resp = await Http.GetAsync(url, ct);
                var mediaType = resp.Content.Headers.ContentType?.MediaType ?? "";

                if (resp.IsSuccessStatusCode && mediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
                    return await resp.Content.ReadAsByteArrayAsync(ct);

                lastError = $"HTTP {(int)resp.StatusCode}";
            }
            catch (HttpRequestException ex)
            {
                lastError = ex.Message;
            }
            catch (TaskCanceledException) when (!ct.IsCancellationRequested)
            {
                lastError = "таймаут";
            }

            if (attempt == 1) await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }

        throw new AvatarException(lastError);
    }
}
