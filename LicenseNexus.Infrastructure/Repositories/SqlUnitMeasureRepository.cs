using LicenseNexus.Domain.Entities;
using LicenseNexus.Domain.Interfaces;
using LicenseNexus.Infrastructure.Data.Contexts;
using Microsoft.EntityFrameworkCore;

namespace LicenseNexus.Infrastructure.Repositories;

public class SqlUnitMeasureRepository(ExtendedSqlContext context) : BaseSqlRepository<UnitMeasure>(context), IUnitMeasureRepository
{
    public Task<IEnumerable<UnitMeasure>> GetAllAsync() => base.GetAllAsync();

    public Task<UnitMeasure?> GetByIdAsync(int id) => base.GetByIdAsync(id);

    public override async Task UpdateAsync(UnitMeasure unitMeasure)
    {
        await context.UnitMeasures
            .Where(um => um.Id == unitMeasure.Id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(um => um.Name, unitMeasure.Name)
            );
    }
}
