using LicenseNexus.Domain.Entities;
using LicenseNexus.Domain.Interfaces;
using LicenseNexus.Infrastructure.Data.Contexts;
using Microsoft.EntityFrameworkCore;

namespace LicenseNexus.Infrastructure.Repositories;

public class SqlTagRepository(ExtendedSqlContext context) : BaseSqlRepository<Tag>(context), ITagRepository
{
    public Task<IEnumerable<Tag>> GetAllAsync() => base.GetAllAsync();

    public Task<Tag?> GetByIdAsync(int id) => base.GetByIdAsync(id);

    public override async Task UpdateAsync(Tag tag)
    {
        await context.Tags
            .Where(t => t.Id == tag.Id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(t => t.Name, tag.Name)
            );
    }
}
