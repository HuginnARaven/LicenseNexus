using LicenseNexus.Domain.Entities;
using LicenseNexus.Domain.Interfaces;
using LicenseNexus.Infrastructure.Data.Contexts;
using Microsoft.EntityFrameworkCore;

namespace LicenseNexus.Infrastructure.Repositories;

public class SqlProductTypeRepository(ExtendedSqlContext context) : BaseSqlRepository<ProductType>(context), IProductTypeRepository
{
    public Task<IEnumerable<ProductType>> GetAllAsync() => base.GetAllAsync();

    public Task<ProductType?> GetByIdAsync(int id) => base.GetByIdAsync(id);

    public override async Task UpdateAsync(ProductType productType)
    {
        await context.ProductTypes
            .Where(pt => pt.Id == productType.Id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(pt => pt.TypeName, productType.TypeName)
            );
    }
}
