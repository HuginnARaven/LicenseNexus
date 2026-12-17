using LicenseNexus.Domain.Entities;
using LicenseNexus.Domain.Interfaces;
using LicenseNexus.Infrastructure.Data.Contexts;
using Microsoft.EntityFrameworkCore;

namespace LicenseNexus.Infrastructure.Repositories;

public class SqlCategoryRepository(ExtendedSqlContext context) : BaseSqlRepository<Category>(context), ICategoryRepository
{
    public async Task<IEnumerable<Category>> GetAllAsync()
    {
        return await context.Categories
            .AsNoTracking()
            .Include(c => c.ProductGroups)
            .ToListAsync();
    }

    public async Task<Category?> GetByIdAsync(int id)
    {
        return await context.Categories
            .AsNoTracking()
            .Include(c => c.ProductGroups)
            .FirstOrDefaultAsync(c => c.Id == id);
    }

    public override async Task UpdateAsync(Category category)
    {
        await context.Categories
            .Where(c => c.Id == category.Id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(c => c.CategoryName, category.CategoryName)
                .SetProperty(c => c.IsActive, category.IsActive)
                .SetProperty(c => c.Description, category.Description)
                .SetProperty(c => c.Author, category.Author)
            );
    }
}
