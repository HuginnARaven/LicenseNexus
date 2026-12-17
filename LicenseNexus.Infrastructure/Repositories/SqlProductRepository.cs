using LicenseNexus.Domain.Entities;
using LicenseNexus.Domain.Exceptions;
using LicenseNexus.Domain.Interfaces;
using LicenseNexus.Domain.Models;
using LicenseNexus.Infrastructure.Data.Contexts;
using Microsoft.EntityFrameworkCore;

namespace LicenseNexus.Infrastructure.Repositories;

public class SqlProductRepository : BaseSqlRepository<Product>, IProductRepository
{
    private readonly ExtendedSqlContext _sqlContext;

    public SqlProductRepository(ExtendedSqlContext sqlContext) : base(sqlContext)
    {
        _sqlContext = sqlContext;
    }

    public async Task<ProductModel?> GetByIdAsync(int id)
    {
        var product = await GetBaseQuery()
            .FirstOrDefaultAsync(p => p.Id == id);

        return product == null ? null : MapToModel(product);
    }

    public async Task<IEnumerable<ProductModel>> GetAllAsync(int afterId = 0, int limit = 5000)
    {
        var safeLimit = limit <= 0 ? 5000 : limit;
        var products = await GetBaseQuery()
            .Where(p => p.Id > afterId)
            .OrderBy(p => p.Id)
            .Take(safeLimit)
            .ToListAsync();
        return products.Select(MapToModel);
    }

    public async Task<PaginatedResult<ProductListItemModel>> GetPaginatedAsync(
        int page, int pageSize,
        int? categoryId, int? groupId,
        int? vendorId, string? search,
        double? priceFrom, double? priceTo,
        bool? isPromo, string[]? tags)
    {
        IQueryable<Product> query = _sqlContext.Products.AsNoTracking();

        if (categoryId.HasValue)
            query = query.Where(p => p.ProductGroup != null && p.ProductGroup.CategoryId == categoryId.Value);

        if (groupId.HasValue)
            query = query.Where(p => p.ProductGroupId == groupId.Value);

        if (vendorId.HasValue)
            query = query.Where(p => p.VendorId == vendorId.Value);

        if (isPromo.HasValue)
            query = query.Where(p => p.IsPromo == isPromo.Value);

        // if (priceFrom.HasValue && priceTo.HasValue)
        // {
        //     var minPrice = (decimal)priceFrom.Value;
        //     var maxPrice = (decimal)priceTo.Value;
        //     query = query.Where(p => p.Prices.Any(pr => pr.Price >= minPrice && pr.Price <= maxPrice));
        // }
        // else if (priceFrom.HasValue)
        // {
        //     var minPrice = (decimal)priceFrom.Value;
        //     query = query.Where(p => p.Prices.Any(pr => pr.Price >= minPrice));
        // }
        // else if (priceTo.HasValue)
        // {
        //     var maxPrice = (decimal)priceTo.Value;
        //     query = query.Where(p => p.Prices.Any(pr => pr.Price <= maxPrice));
        // }
        
        // TODO: Temporary workaround for locale-formatted PriceFrom/PriceTo values in PayloadGenerator (missing InvariantCulture caused huge numbers). Remove or simplify to direct (decimal) cast once PayloadGenerator uses InvariantCulture for new benchmark runs.
        const double maxSqlPrice = 9_000_000_000_000_000d;
        static decimal ClampToSqlDecimal(double value) =>
            value >= maxSqlPrice ? 9_000_000_000_000_000m :
            value <= -maxSqlPrice ? -9_000_000_000_000_000m :
            Math.Round((decimal)value, 2);

        if (priceFrom.HasValue && priceTo.HasValue)
        {
            var minPrice = ClampToSqlDecimal(priceFrom.Value);
            var maxPrice = ClampToSqlDecimal(priceTo.Value);
            query = query.Where(p => p.Prices.Any(pr => pr.Price >= minPrice && pr.Price <= maxPrice));
        }
        else if (priceFrom.HasValue)
        {
            var minPrice = ClampToSqlDecimal(priceFrom.Value);
            query = query.Where(p => p.Prices.Any(pr => pr.Price >= minPrice));
        }
        else if (priceTo.HasValue)
        {
            var maxPrice = ClampToSqlDecimal(priceTo.Value);
            query = query.Where(p => p.Prices.Any(pr => pr.Price <= maxPrice));
        }

        if (tags != null && tags.Length > 0)
        {
            foreach (var tagName in tags)
            {
                var currentTag = tagName;
                query = query.Where(p => p.ProductTags.Any(pt => pt.Tag != null && pt.Tag.Name == currentTag));
            }
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var cleanSearch = search.Trim();
            query = query.Where(p =>
                p.Title.Contains(cleanSearch) ||
                (p.Sku != null && p.Sku.Contains(cleanSearch)) ||
                (p.ShortDescription != null && p.ShortDescription.Contains(cleanSearch)));
        }

        var totalCount = await query.CountAsync();
        var skip = (page - 1) * pageSize;

        var items = await query
            .OrderBy(p => p.Id)
            .Skip(skip)
            .Take(pageSize)
            .Select(p => new ProductListItemModel
            {
                Id = p.Id,
                Sku = p.Sku ?? string.Empty,
                Title = p.Title,
                IsPromo = p.IsPromo,
                IsTop = p.IsTop,
                IsNew = p.IsNew,
                Logo = p.Logo,
                VendorName = p.Vendor != null ? p.Vendor.Name : string.Empty,
                CategoryName = p.ProductGroup != null && p.ProductGroup.Category != null
                    ? p.ProductGroup.Category.CategoryName
                    : string.Empty,
                GroupName = p.ProductGroup != null ? p.ProductGroup.Name : string.Empty,
                CurrencyLiteralCode = p.Currency != null ? p.Currency.LiteralCode : string.Empty,
                BasePrice = p.Prices
                    .OrderBy(pr => pr.Id)
                    .Select(pr => (decimal?)pr.Price)
                    .FirstOrDefault() ?? 0m
            })
            .ToListAsync();

        return new PaginatedResult<ProductListItemModel>
        {
            Items = items,
            TotalCount = totalCount,
            Page = page,
            PageSize = pageSize
        };
    }

    public async Task<ProductModel?> AddAsync(ProductModel productModel)
    {
        var product = MapToDomain(productModel);
        var added = await base.AddAsync(product);
        if (added == null)
            return null;

        productModel.Id = added.Id;
        return productModel;
    }

    public async Task UpdateAsync(ProductModel productModel)
    {
        var product = MapToDomain(productModel);
        await base.UpdateAsync(product);
    }

    public async Task PatchAsync(int id, ProductPatchFieldsModel updates)
    {
        var product = new Product { Id = id };
        _sqlContext.Products.Attach(product);
        var entry = _sqlContext.Entry(product);

        if (!string.IsNullOrWhiteSpace(updates.Sku))
        {
            product.Sku = updates.Sku;
            entry.Property(p => p.Sku).IsModified = true;
        }

        if (!string.IsNullOrWhiteSpace(updates.Title))
        {
            product.Title = updates.Title;
            entry.Property(p => p.Title).IsModified = true;
        }

        if (!string.IsNullOrWhiteSpace(updates.ShortDescription))
        {
            product.ShortDescription = updates.ShortDescription;
            entry.Property(p => p.ShortDescription).IsModified = true;
        }

        if (updates.QuantityMin.HasValue)
        {
            product.QuantityMin = updates.QuantityMin.Value;
            entry.Property(p => p.QuantityMin).IsModified = true;
        }

        if (updates.QuantityMax.HasValue)
        {
            product.QuantityMax = updates.QuantityMax.Value;
            entry.Property(p => p.QuantityMax).IsModified = true;
        }

        if (updates.StartDate.HasValue)
        {
            product.StartDate = updates.StartDate;
            entry.Property(p => p.StartDate).IsModified = true;
        }

        if (updates.EndDate.HasValue)
        {
            product.EndDate = updates.EndDate;
            entry.Property(p => p.EndDate).IsModified = true;
        }

        if (updates.IsPromo.HasValue)
        {
            product.IsPromo = updates.IsPromo.Value;
            entry.Property(p => p.IsPromo).IsModified = true;
        }

        if (updates.IsTop.HasValue)
        {
            product.IsTop = updates.IsTop.Value;
            entry.Property(p => p.IsTop).IsModified = true;
        }

        if (updates.IsNew.HasValue)
        {
            product.IsNew = updates.IsNew.Value;
            entry.Property(p => p.IsNew).IsModified = true;
        }

        if (!string.IsNullOrWhiteSpace(updates.Logo))
        {
            product.Logo = updates.Logo;
            entry.Property(p => p.Logo).IsModified = true;
        }

        if (!string.IsNullOrWhiteSpace(updates.Author))
        {
            product.Author = updates.Author;
            entry.Property(p => p.Author).IsModified = true;
        }

        if (updates.Vendor != null)
        {
            product.VendorId = updates.Vendor.Id;
            entry.Property(p => p.VendorId).IsModified = true;
        }

        if (updates.ProductTypeId.HasValue)
        {
            product.ProductTypeId = updates.ProductTypeId.Value;
            entry.Property(p => p.ProductTypeId).IsModified = true;
        }

        if (updates.UnitMeasureId.HasValue)
        {
            product.UnitMeasureId = updates.UnitMeasureId.Value;
            entry.Property(p => p.UnitMeasureId).IsModified = true;
        }

        if (updates.Currency != null)
        {
            product.CurrencyId = updates.Currency.Id;
            entry.Property(p => p.CurrencyId).IsModified = true;
        }

        if (updates.Group != null)
        {
            product.ProductGroupId = updates.Group.Id;
            entry.Property(p => p.ProductGroupId).IsModified = true;
        }

        await _sqlContext.SaveChangesAsync();
    }

    public async Task<ProductPriceModel?> GetPriceAsync(int productId, int priceId)
    {
        return await _sqlContext.ProductPrices
            .AsNoTracking()
            .Where(p => p.Id == priceId && p.ProductId == productId)
            .Select(p => new ProductPriceModel
            {
                Id = p.Id,
                Price = p.Price,
                TermDuration = p.TermDuration,
                BillingPlan = p.BillingPlan,
                CountryCode = p.CountryCode,
                Segment = p.Segment,
                StartDate = p.StartDate
            })
            .FirstOrDefaultAsync();
    }

    public async Task<bool> ExistsPriceAsync(long priceId, long productId, CancellationToken cancellationToken = default)
    {
        return await _sqlContext.ProductPrices.AnyAsync(
            p => p.Id == priceId && p.ProductId == productId,
            cancellationToken);
    }

    public async Task<ProductPrice?> AddPrice(ProductPrice price)
    {
        _sqlContext.ProductPrices.Add(price);
        var res = await _sqlContext.SaveChangesAsync();
        return res > 0 ? price : null;
    }

    public async Task UpdatePrice(ProductPrice price)
    {
        await _sqlContext.ProductPrices
            .Where(p => p.Id == price.Id && p.ProductId == price.ProductId)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(p => p.Price, price.Price)
                .SetProperty(p => p.TermDuration, price.TermDuration)
                .SetProperty(p => p.BillingPlan, price.BillingPlan)
                .SetProperty(p => p.CountryCode, price.CountryCode)
                .SetProperty(p => p.Segment, price.Segment)
                .SetProperty(p => p.StartDate, price.StartDate)
            );
    }

    public async Task DeletePrice(int productId, int priceId)
    {
        await _sqlContext.ProductPrices
            .Where(p => p.Id == priceId && p.ProductId == productId)
            .ExecuteDeleteAsync();
    }

    public async Task AddTag(int productId, int tagId)
    {
        var tagExists = await _sqlContext.Tags.AnyAsync(t => t.Id == tagId);
        if (!tagExists)
            throw new NotFoundException($"Tag with ID {tagId} not found");

        await _sqlContext.ProductTags.AddAsync(new ProductTag
        {
            TagId = tagId,
            ProductId = productId
        });
        await _sqlContext.SaveChangesAsync();
    }

    public async Task DeleteTag(int productId, int tagId)
    {
        await _sqlContext.ProductTags
            .Where(t => t.ProductId == productId && t.TagId == tagId)
            .ExecuteDeleteAsync();
    }

    private IQueryable<Product> GetBaseQuery()
    {
        return _sqlContext.Products
            .AsNoTracking()
            .Include(p => p.Vendor)
            .Include(p => p.ProductType)
            .Include(p => p.UnitMeasure)
            .Include(p => p.Currency)
            .Include(p => p.ProductGroup).ThenInclude(pg => pg!.Category)
            .Include(p => p.Prices)
            .Include(p => p.FullDescriptions)
            .Include(p => p.ProductTags).ThenInclude(pt => pt.Tag)
            .AsSplitQuery();
    }

    private static Product MapToDomain(ProductModel model)
    {
        return new Product
        {
            Id = model.Id,
            Sku = model.Sku,
            Title = model.Title,
            ShortDescription = model.Attributes.ShortDescription,
            VendorId = model.Classification.Vendor.Id,
            ProductTypeId = model.Classification.TypeId,
            UnitMeasureId = model.Classification.UnitMeasureId,
            CurrencyId = model.Currency.Id,
            ProductGroupId = model.Classification.Group.Id,
            QuantityMin = model.Attributes.QuantityMin,
            QuantityMax = model.Attributes.QuantityMax,
            StartDate = model.Attributes.StartDate,
            EndDate = model.Attributes.EndDate,
            IsPromo = model.Attributes.IsPromo,
            IsTop = model.Attributes.IsTop,
            IsNew = model.Attributes.IsNew,
            Logo = model.Attributes.Logo,
            CreatedDate = model.Attributes.CreatedDate,
            Author = model.Attributes.Author,
        };
    }

    private static ProductModel MapToModel(Product p)
    {
        return new ProductModel
        {
            Id = p.Id,
            Sku = p.Sku ?? string.Empty,
            Title = p.Title,
            IsActive = (p.ProductGroup?.IsActive ?? false) && (p.ProductGroup?.Category?.IsActive ?? false),
            Classification = new ClassificationModel
            {
                TypeId = p.ProductTypeId,
                TypeName = p.ProductType?.TypeName ?? string.Empty,
                UnitMeasureId = p.UnitMeasureId,
                UnitMeasureName = p.UnitMeasure?.Name ?? string.Empty,
                Vendor = new VendorModel
                {
                    Id = p.VendorId,
                    Name = p.Vendor?.Name ?? string.Empty,
                    CountryCode = p.Vendor?.CountryCode ?? string.Empty
                },
                Group = new GroupModel
                {
                    Id = p.ProductGroupId,
                    Name = p.ProductGroup?.Name ?? string.Empty,
                    CategoryId = p.ProductGroup?.CategoryId ?? 0,
                    CategoryName = p.ProductGroup?.Category?.CategoryName ?? string.Empty
                }
            },
            Attributes = new AttributesModel
            {
                ShortDescription = p.ShortDescription ?? string.Empty,
                QuantityMin = p.QuantityMin,
                QuantityMax = p.QuantityMax,
                IsPromo = p.IsPromo,
                IsTop = p.IsTop,
                IsNew = p.IsNew,
                Logo = p.Logo,
                StartDate = p.StartDate,
                EndDate = p.EndDate,
                CreatedDate = p.CreatedDate,
                Author = p.Author
            },
            Tags = p.ProductTags.Select(pt => new TagModel
            {
                Id = pt.TagId,
                Name = pt.Tag?.Name ?? string.Empty
            }).ToList(),
            Descriptions = p.FullDescriptions.Select(d => new DescriptionModel
            {
                Id = d.Id,
                FullText = d.FullText,
                LanguageCode = d.LanguageCode
            }).ToList(),
            Currency = new CurrencyModel
            {
                Id = p.CurrencyId,
                LiteralCode = p.Currency?.LiteralCode ?? string.Empty,
                Name = p.Currency?.Name ?? string.Empty
            },
            Prices = p.Prices.Select(pr => new ProductPriceModel
            {
                Id = pr.Id,
                Price = pr.Price,
                TermDuration = pr.TermDuration,
                BillingPlan = pr.BillingPlan,
                Segment = pr.Segment,
                CountryCode = pr.CountryCode,
                StartDate = pr.StartDate
            }).ToList()
        };
    }
}
