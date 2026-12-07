using System.Globalization;
using BookMyMovie.Web.Data;
using BookMyMovie.Web.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace BookMyMovie.Web.Services;

/// <summary>The city the visitor is browsing, remembered in a cookie.</summary>
public sealed class CityContext(AppDbContext db, IHttpContextAccessor httpContextAccessor, IMemoryCache cache)
{
    public const string CookieName = "bmm_city";
    private const string CacheKey = "active-cities";

    private City? _current;
    private bool _resolved;

    public async Task<IReadOnlyList<City>> GetCitiesAsync(CancellationToken cancellationToken = default)
    {
        var cities = await cache.GetOrCreateAsync(CacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            return await db.Cities.AsNoTracking()
                .Where(c => c.IsActive)
                .OrderBy(c => c.Name)
                .ToListAsync(cancellationToken);
        });

        return cities ?? [];
    }

    public async Task<City?> GetCurrentCityAsync(CancellationToken cancellationToken = default)
    {
        if (_resolved)
        {
            return _current;
        }

        var cities = await GetCitiesAsync(cancellationToken);
        var cookie = httpContextAccessor.HttpContext?.Request.Cookies[CookieName];
        _current = int.TryParse(cookie, NumberStyles.Integer, CultureInfo.InvariantCulture, out var cityId)
            ? cities.FirstOrDefault(c => c.Id == cityId)
            : null;
        _current ??= cities.FirstOrDefault();
        _resolved = true;
        return _current;
    }

    public void SetCurrentCity(int cityId)
    {
        httpContextAccessor.HttpContext?.Response.Cookies.Append(
            CookieName,
            cityId.ToString(CultureInfo.InvariantCulture),
            new CookieOptions
            {
                Expires = DateTimeOffset.UtcNow.AddYears(1),
                HttpOnly = true,
                IsEssential = true,
                SameSite = SameSiteMode.Lax,
            });
    }

    /// <summary>Call after cities are added, renamed or (de)activated.</summary>
    public static void InvalidateCache(IMemoryCache cache) => cache.Remove(CacheKey);
}
