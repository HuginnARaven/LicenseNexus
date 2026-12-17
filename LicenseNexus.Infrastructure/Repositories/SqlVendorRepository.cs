using LicenseNexus.Domain.Entities;
using LicenseNexus.Domain.Interfaces;
using LicenseNexus.Infrastructure.Data.Contexts;
using Microsoft.EntityFrameworkCore;

namespace LicenseNexus.Infrastructure.Repositories;

public class SqlVendorRepository(ExtendedSqlContext context) : BaseSqlRepository<Vendor>(context), IVendorRepository
{
    public Task<IEnumerable<Vendor>> GetAllAsync() => base.GetAllAsync();

    public Task<Vendor?> GetByIdAsync(int id) => base.GetByIdAsync(id);

    public override async Task UpdateAsync(Vendor vendor)
    {
        await context.Vendors
            .Where(v => v.Id == vendor.Id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(v => v.Name, vendor.Name)
                .SetProperty(v => v.OriginalName, vendor.OriginalName)
                .SetProperty(v => v.Description, vendor.Description)
                .SetProperty(v => v.CountryCode, vendor.CountryCode)
                .SetProperty(v => v.Logo, vendor.Logo)
            );
    }
}
