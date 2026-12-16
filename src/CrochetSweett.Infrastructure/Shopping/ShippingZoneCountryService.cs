using CrochetSweett.Application.Common;
using CrochetSweett.Application.Shopping;
using CrochetSweett.Domain.Common;
using CrochetSweett.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CrochetSweett.Infrastructure.Shopping;

internal sealed class ShippingZoneCountryService(AppDbContext db) : IShippingZoneCountryService
{
    private const string Field = "Countries";

    public async Task<OperationResult> SaveCountriesAsync(int zoneId, IReadOnlyList<string> countryCodes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(countryCodes);

        var zones = await db.ShippingZones.ToListAsync(cancellationToken);
        var zone = zones.FirstOrDefault(z => z.Id == zoneId);
        if (zone is null)
        {
            return OperationResult.NotFound();
        }

        var codes = countryCodes
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c.Trim().ToUpperInvariant())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (codes.Find(c => Countries.Find(c) is null) is { } unknown)
        {
            return OperationResult.Fail(Field, $"Tanınmayan ülke: \"{unknown}\".");
        }

        foreach (var code in codes)
        {
            var owner = zones.FirstOrDefault(z => z.Id != zoneId && z.Lists(code));
            if (owner is not null)
            {
                var name = Countries.Find(code)!.Tr;
                return OperationResult.Fail(Field, $"{name} zaten \"{owner.Name}\" bölgesinde. Önce o bölgeden çıkarın.");
            }
        }

        try
        {
            zone.SetCountries(codes);
            await db.SaveChangesAsync(cancellationToken);
            return OperationResult.Success(zone.Id);
        }
        catch (DomainException ex)
        {
            return OperationResult.Fail(Field, ex.Message);
        }
        catch (DbUpdateConcurrencyException)
        {
            return OperationResult.Conflict();
        }
    }
}
