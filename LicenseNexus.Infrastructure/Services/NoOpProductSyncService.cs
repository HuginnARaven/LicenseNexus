using LicenseNexus.Domain.Entities;
using LicenseNexus.Domain.Interfaces;

namespace LicenseNexus.Infrastructure.Services;

public class NoOpProductSyncService : IProductSyncService
{
    public Task UpdateVendorAsync(Vendor vendor, CancellationToken ct) => Task.CompletedTask;
    public Task UpdateCategoryAsync(Category category, CancellationToken ct) => Task.CompletedTask;
    public Task UpdateGroupAsync(ProductGroup group, CancellationToken ct) => Task.CompletedTask;
    public Task UpdateProductTypeAsync(ProductType productType, CancellationToken ct) => Task.CompletedTask;
    public Task UpdateUnitMeasureAsync(UnitMeasure unitMeasure, CancellationToken ct) => Task.CompletedTask;
    public Task UpdateCurrencyAsync(Currency currency, CancellationToken ct) => Task.CompletedTask;
    public Task UpdateTagAsync(Tag tag, CancellationToken ct) => Task.CompletedTask;
}
