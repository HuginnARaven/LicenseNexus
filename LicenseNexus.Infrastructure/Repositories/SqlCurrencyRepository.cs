using LicenseNexus.Domain.Entities;
using LicenseNexus.Domain.Interfaces;
using LicenseNexus.Infrastructure.Data.Contexts;
using Microsoft.EntityFrameworkCore;

namespace LicenseNexus.Infrastructure.Repositories;

public class SqlCurrencyRepository(ExtendedSqlContext context) : BaseSqlRepository<Currency>(context), ICurrencyRepository
{
    public Task<IEnumerable<Currency>> GetAllAsync() => base.GetAllAsync();

    public Task<Currency?> GetByIdAsync(int id) => base.GetByIdAsync(id);

    public override async Task UpdateAsync(Currency currency)
    {
        await context.Currencies
            .Where(c => c.Id == currency.Id)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(c => c.LiteralCode, currency.LiteralCode)
                .SetProperty(c => c.Name, currency.Name)
                .SetProperty(c => c.CountryCode, currency.CountryCode)
            );
    }
}
