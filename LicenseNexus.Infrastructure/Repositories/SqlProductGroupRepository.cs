using LicenseNexus.Domain.Entities;
using LicenseNexus.Domain.Interfaces;
using LicenseNexus.Infrastructure.Data.Contexts;
using Microsoft.EntityFrameworkCore;

namespace LicenseNexus.Infrastructure.Repositories;

public class SqlProductGroupRepository(ExtendedSqlContext context) : BaseSqlRepository<ProductGroup>(context), IProductGroupRepository
{
    public Task<IEnumerable<ProductGroup>> GetAllAsync() => base.GetAllAsync();

    public Task<ProductGroup?> GetByIdAsync(int id) => base.GetByIdAsync(id);

    public override async Task UpdateAsync(ProductGroup group)
    {
        await context.ProductGroups
            .Where(g => g.Id == group.Id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(g => g.Name, group.Name)
                .SetProperty(g => g.IsActive, group.IsActive)
                .SetProperty(g => g.Note, group.Note)
                .SetProperty(g => g.Author, group.Author)
            );
    }
}
