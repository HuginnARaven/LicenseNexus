using Bogus;
using LicenseNexus.Application.DTOs;
using LicenseNexus.Domain.Models;

namespace LicenseNexus.LoadTests.Helpers
{
    public static class PayloadGenerator
    {
        private readonly record struct ProductOrderMeta(int[] PriceIds, int QuantityMin, int QuantityMax);

        private static Faker<ProductFilterDto> FilterFaker = null!;
        private static Faker<ProductPatchFieldsDto> PatchFaker = null!;
        private static Faker<ProductPatchFieldsDto> PartialPatchFaker = null!;
        private static Faker<ProductRequestDto> PostFaker = null!;
        private static Faker<OrderRequestDto> OrderFaker = null!;
        private static Faker<OrderProductRequestDto> OrderProductFaker = null!;
        
        private static Dictionary<int, ProductOrderMeta> ProductsMetaMap = new();
        private static int[] ProductIds = [];
        private static int[] VendorIds = [];
        private static int[] GroupIds = [];
        private static int[] TypeIds = [];
        private static int[] UnitMeasureIds = [];
        private static int[] CurrencyIds = [];
        private static int[] CustomerIds = [];
        private static int[] OrderStatusIds = [];
        private static string[] SearchTerms = [];
        private static string[] TagNames = [];
        
        private static ProductFilterDto[] PreGeneratedFilters = [];
        private static string[] PreGeneratedSearchUrls = [];
        
        public static void Initialize(
            List<ProductModel> products, int[] vendorIds, int[] groupIds, 
            int[] typeIds, int[] unitMeasureIds, int[] currencyIds,
            int[] customerIds, int[] orderStatusIds, string[] terms, 
            string[] tagNames)
        {
            ProductsMetaMap = new Dictionary<int, ProductOrderMeta>(products.Count);
            ProductIds = new int[products.Count];

            for (var i = 0; i < products.Count; i++)
            {
                var p = products[i];
                ProductIds[i] = p.Id;

                var priceIds = new int[p.Prices.Count];
                for (var j = 0; j < p.Prices.Count; j++)
                {
                    priceIds[j] = p.Prices[j].Id;
                }

                ProductsMetaMap[p.Id] = new ProductOrderMeta(
                    priceIds,
                    p.Attributes.QuantityMin,
                    p.Attributes.QuantityMax);
            }

            VendorIds = vendorIds;
            GroupIds = groupIds;
            TypeIds = typeIds;
            UnitMeasureIds = unitMeasureIds;
            CurrencyIds = currencyIds;
            CustomerIds = customerIds;
            OrderStatusIds = orderStatusIds;
            SearchTerms = terms;
            TagNames = tagNames;
            
            InitializeFakers();
            
            PreGeneratedFilters = FilterFaker.Generate(10000).ToArray();
            PreGeneratedSearchUrls = PreGeneratedFilters.Select(BuildQueryString).ToArray();
        }

        private static void InitializeFakers()
        {
            FilterFaker = new Faker<ProductFilterDto>()
                .RuleFor(p => p.GroupId, f => GroupIds.Length > 0 ? f.PickRandom(GroupIds) : null)
                .RuleFor(f => f.VendorId, f => f.Random.Bool() && VendorIds.Length > 0 ? f.PickRandom(VendorIds) : null)
                .RuleFor(f => f.Search, f => f.Random.Bool() && SearchTerms.Length > 0 ? f.PickRandom(SearchTerms) : null)
                .RuleFor(f => f.PriceFrom, f => f.Random.Bool() ? f.Random.Double(10, 100) : null)
                .RuleFor(f => f.PriceTo, (f, o) => o.PriceFrom.HasValue ? f.Random.Double(o.PriceFrom.Value, 1000) : null)
                .RuleFor(p => p.IsPromo, f => f.Random.Bool())
                .RuleFor(f => f.Tags, f => f.Random.Bool() && TagNames.Length > 0 ? f.PickRandom(TagNames, f.Random.Int(1, 2)).ToArray() : null)
                .RuleFor(f => f.Page, f => f.Random.Int(1, 5))
                .RuleFor(f => f.PageSize, f => f.PickRandom(10, 20, 50));

            PatchFaker = new Faker<ProductPatchFieldsDto>()
                .RuleFor(p => p.Sku, f => f.Commerce.Ean13())
                .RuleFor(p => p.Title, f => f.Commerce.ProductName())
                .RuleFor(p => p.ShortDescription, f => f.Lorem.Sentence())
                .RuleFor(p => p.QuantityMin, f => f.Random.Int(1, 10))
                .RuleFor(p => p.QuantityMax, (f, p) => (p.QuantityMin ?? 1) + f.Random.Int(10, 100))
                .RuleFor(p => p.StartDate, f => f.Date.Past())
                .RuleFor(p => p.EndDate, f => f.Date.Future())
                .RuleFor(p => p.IsPromo, f => f.Random.Bool())
                .RuleFor(p => p.IsTop, f => f.Random.Bool())
                .RuleFor(p => p.IsNew, f => f.Random.Bool())
                .RuleFor(p => p.Logo, f => f.Image.PicsumUrl())
                .RuleFor(p => p.Author, f => f.Name.FullName())
                .RuleFor(p => p.VendorId, f => VendorIds.Length > 0 ? f.PickRandom(VendorIds) : null)
                .RuleFor(p => p.ProductGroupId, f => GroupIds.Length > 0 ? f.PickRandom(GroupIds) : null)
                .RuleFor(p => p.ProductTypeId, f => TypeIds.Length > 0 ? f.PickRandom(TypeIds) : null)
                .RuleFor(p => p.UnitMeasureId, f => UnitMeasureIds.Length > 0 ? f.PickRandom(UnitMeasureIds) : null)
                .RuleFor(p => p.CurrencyId, f => CurrencyIds.Length > 0 ? f.PickRandom(CurrencyIds) : null);

            PartialPatchFaker = new Faker<ProductPatchFieldsDto>()
                .RuleFor(p => p.Title, f => f.Commerce.ProductName())
                .RuleFor(p => p.ShortDescription, f => f.Lorem.Sentence())
                .RuleFor(p => p.IsPromo, f => f.Random.Bool())
                .RuleFor(p => p.IsTop, f => f.Random.Bool())
                .RuleFor(p => p.IsNew, f => f.Random.Bool());
            
            PostFaker = new Faker<ProductRequestDto>()
                .RuleFor(p => p.Sku, f => f.Commerce.Ean13())
                .RuleFor(p => p.Title, f => f.Commerce.ProductName())
                .RuleFor(p => p.ShortDescription, f => f.Lorem.Sentence())
                .RuleFor(p => p.QuantityMin, f => f.Random.Int(1, 10))
                .RuleFor(p => p.QuantityMax, f => f.Random.Int(10, 100))
                .RuleFor(p => p.StartDate, f => f.Date.Past())
                .RuleFor(p => p.EndDate, f => f.Date.Future())
                .RuleFor(p => p.IsPromo, f => f.Random.Bool())
                .RuleFor(p => p.IsTop, f => f.Random.Bool())
                .RuleFor(p => p.IsNew, f => f.Random.Bool())
                .RuleFor(p => p.Logo, f => f.Image.PicsumUrl())
                .RuleFor(p => p.Author, f => f.Name.FullName())
                .RuleFor(p => p.VendorId, f => f.PickRandom(VendorIds))
                .RuleFor(p => p.ProductGroupId, f => f.PickRandom(GroupIds))
                .RuleFor(p => p.ProductTypeId, f => f.PickRandom(TypeIds))
                .RuleFor(p => p.UnitMeasureId, f => f.PickRandom(UnitMeasureIds))
                .RuleFor(p => p.CurrencyId, f => f.PickRandom(CurrencyIds));

            OrderFaker = new Faker<OrderRequestDto>()
                .RuleFor(o => o.CustomerId, f => CustomerIds.Length > 0 ? f.PickRandom(CustomerIds) : 1)
                .RuleFor(o => o.OrderStatusId, f => OrderStatusIds.Length > 0 ? f.PickRandom(OrderStatusIds) : 1)
                .RuleFor(o => o.PostingDate, f => f.Date.Recent())
                .RuleFor(o => o.InvoiceRequested, f => f.Random.Bool());

            OrderProductFaker = new Faker<OrderProductRequestDto>()
                .RuleFor(op => op.ProductId, _ => GetRandomProductId())
                .RuleFor(op => op.PriceId, (f, op) => 
                {
                    var meta = ProductsMetaMap[op.ProductId];
                    return meta.PriceIds.Length > 0 ? f.PickRandom(meta.PriceIds) : 0;
                })
                .RuleFor(op => op.Quantity, (f, op) => 
                {
                    var meta = ProductsMetaMap[op.ProductId];
                    var min = Math.Max(1, meta.QuantityMin);
                    var max = Math.Max(min, meta.QuantityMax);
                    return f.Random.Int(min, max);
                })
                .RuleFor(op => op.CustomerPrice, f => f.Finance.Amount(10, 500))
                .RuleFor(op => op.Status, f => f.PickRandom("Pending", "Shipped", "Delivered"));
        }

        public static int GetRandomProductId()
        {
            if (ProductIds.Length == 0) throw new Exception("ProductIds not initialized!");
            return ProductIds[Random.Shared.Next(ProductIds.Length)];
        }
        
        public static int GetRandomVendorId()
        {
            if (VendorIds.Length == 0) throw new Exception("VendorIds not initialized!");
            return VendorIds[Random.Shared.Next(VendorIds.Length)];
        }

        public static ProductPatchFieldsDto GetRandomPatch() => PatchFaker.Generate();
        public static ProductPatchFieldsDto GetRandomPartialPatch() => PartialPatchFaker.Generate();
        public static ProductRequestDto GetRandomNewProduct() => PostFaker.Generate();
        //public static ProductFilterDto GetRandomFilter() => FilterFaker.Generate();
        public static double GetRandomDouble() => Random.Shared.NextDouble();
        
        public static OrderRequestDto GetRandomOrder() => OrderFaker.Generate();
        
        public static List<OrderProductRequestDto> GetRandomOrderProducts(int count)
        {
             return OrderProductFaker.Generate(count);
        }
        
        public static string GetRandomSearchTerm()
        {
            if (SearchTerms.Length == 0) return "Laptop"; // Fallback
            return SearchTerms[Random.Shared.Next(SearchTerms.Length)];
        }
        
        public static ProductFilterDto GetRandomFilter() 
        {
            return PreGeneratedFilters[Random.Shared.Next(PreGeneratedFilters.Length)];
        }
    
        public static string GetRandomPreGeneratedUrl()
        {
            return PreGeneratedSearchUrls[Random.Shared.Next(PreGeneratedSearchUrls.Length)];
        }
    
        private static string BuildQueryString(ProductFilterDto filter)
        {
            var queryParams = new List<string>(); 
            if (filter.CategoryId.HasValue) queryParams.Add($"CategoryId={filter.CategoryId}"); 
            if (filter.GroupId.HasValue) queryParams.Add($"GroupId={filter.GroupId}"); 
            if (filter.VendorId.HasValue) queryParams.Add($"VendorId={filter.VendorId}"); 
            //if (!string.IsNullOrEmpty(filter.Search)) queryParams.Add($"Search={Uri.EscapeDataString(filter.Search)}"); 
            // TODO: Format PriceFrom and PriceTo with ToString("F2", CultureInfo.InvariantCulture) before starting new benchmark runs (and remove the ClampToSqlDecimal workaround in SqlProductRepository).
            if (filter.PriceFrom.HasValue) queryParams.Add($"PriceFrom={filter.PriceFrom}"); 
            if (filter.PriceTo.HasValue) queryParams.Add($"PriceTo={filter.PriceTo}"); 
            if (filter.IsPromo.HasValue) queryParams.Add($"IsPromo={filter.IsPromo.Value.ToString().ToLower()}");
            if (filter.Tags != null && filter.Tags.Any())
            {
                foreach (var tag in filter.Tags)
                {
                    queryParams.Add($"Tags={Uri.EscapeDataString(tag)}");
                }
            }
            queryParams.Add($"Page={filter.Page}"); 
            queryParams.Add($"PageSize={filter.PageSize}"); 
            return string.Join("&", queryParams);
        }
    }
}