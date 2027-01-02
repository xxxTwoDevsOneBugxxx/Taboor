using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;

namespace Taboor_Application.Features.Tenants.Common;

/// <summary>
/// Generates normalized, URL-safe, unique company slugs supporting Arabic and English names.
/// </summary>
public static partial class TenantSlugHelper
{
    private static readonly Dictionary<char, string> ArabicMap = new()
    {
        ['ا'] = "a",
        ['أ'] = "a",
        ['إ'] = "i",
        ['آ'] = "a",
        ['ء'] = "",
        ['ب'] = "b",
        ['ت'] = "t",
        ['ة'] = "a",
        ['ث'] = "th",
        ['ج'] = "j",
        ['ح'] = "h",
        ['خ'] = "kh",
        ['د'] = "d",
        ['ذ'] = "dh",
        ['ر'] = "r",
        ['ز'] = "z",
        ['س'] = "s",
        ['ش'] = "sh",
        ['ص'] = "s",
        ['ض'] = "d",
        ['ط'] = "t",
        ['ظ'] = "z",
        ['ع'] = "a",
        ['غ'] = "gh",
        ['ف'] = "f",
        ['ق'] = "q",
        ['ك'] = "k",
        ['ل'] = "l",
        ['م'] = "m",
        ['ن'] = "n",
        ['ه'] = "h",
        ['و'] = "w",
        ['ؤ'] = "w",
        ['ي'] = "y",
        ['ى'] = "a",
        ['ئ'] = "y",
        ['٠'] = "0",
        ['١'] = "1",
        ['٢'] = "2",
        ['٣'] = "3",
        ['٤'] = "4",
        ['٥'] = "5",
        ['٦'] = "6",
        ['٧'] = "7",
        ['٨'] = "8",
        ['٩'] = "9",
    };

    [GeneratedRegex("[^a-z0-9]+", RegexOptions.Compiled)]
    private static partial Regex NonAlphanumericRegex();

    [GeneratedRegex("-{2,}", RegexOptions.Compiled)]
    private static partial Regex MultiHyphenRegex();

    public static string NormalizeBaseSlug(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return "company";
        }

        var sb = new StringBuilder(input.Length * 2);
        foreach (var ch in input.Trim().ToLowerInvariant())
        {
            // Skip Arabic diacritics (tashkeel) and tatweel
            if ((ch >= '\u064B' && ch <= '\u065F') || ch == '\u0670' || ch == '\u0640')
            {
                continue;
            }

            if (ArabicMap.TryGetValue(ch, out var mapped))
            {
                sb.Append(mapped);
            }
            else if ((ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9'))
            {
                sb.Append(ch);
            }
            else if (char.IsWhiteSpace(ch) || ch == '-' || ch == '_' || ch == '.')
            {
                sb.Append('-');
            }
        }

        var slug = NonAlphanumericRegex().Replace(sb.ToString(), "-");
        slug = MultiHyphenRegex().Replace(slug, "-").Trim('-');

        if (string.IsNullOrWhiteSpace(slug))
        {
            return "company";
        }

        return slug.Length > 85 ? slug[..85].TrimEnd('-') : slug;
    }

    public static async Task<string> GenerateUniqueSlugAsync(
        IApplicationDbContext context,
        string companyName,
        string? explicitSlug,
        CancellationToken ct)
    {
        var baseSlug = NormalizeBaseSlug(string.IsNullOrWhiteSpace(explicitSlug) ? companyName : explicitSlug);

        // Check existing slugs INCLUDING soft-deleted tenants (slug reservation rule).
        var existing = await context.Tenants
            .AsNoTracking()
            .Where(t => t.Slug == baseSlug || t.Slug.StartsWith(baseSlug + "-"))
            .Select(t => t.Slug)
            .ToListAsync(ct);

        var existingSet = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!existingSet.Contains(baseSlug))
        {
            return baseSlug;
        }

        for (var i = 2; i <= 50; i++)
        {
            var candidate = $"{baseSlug}-{i}";
            if (candidate.Length > 100)
            {
                candidate = $"{baseSlug[..(100 - $"-{i}".Length)]}-{i}";
            }

            if (!existingSet.Contains(candidate))
            {
                return candidate;
            }
        }

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var maxBase = Math.Min(baseSlug.Length, 100 - suffix.Length - 1);
        return $"{baseSlug[..maxBase]}-{suffix}";
    }
}
