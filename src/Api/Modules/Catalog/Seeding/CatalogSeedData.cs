using System.Text.Json;

using Bogus;

using Gearnix.Api.Modules.Catalog.Dtos;

namespace Gearnix.Api.Modules.Catalog.Seeding;

/// <summary>
/// The demo catalog (Workflow.md §13.4): a fixed category tree and about 40 products with 120 SKUs, fictional brands
/// only. Names and SKU codes are written by hand because seeding finds existing items by them (slug, SKU code);
/// Bogus, with a fixed seed, only picks prices and spec values, so every build returns exactly the same data.
/// </summary>
public static class CatalogSeedData
{
    public const int RandomSeed = 1910;

    /// <summary>Top-level categories and their sub-categories, in display order (the position is the sort order).</summary>
    public static readonly IReadOnlyList<SeedCategory> Categories =
    [
        new("Điện thoại", []),
        new("Laptop", ["Laptop văn phòng", "Laptop gaming"]),
        new("Linh kiện PC", ["CPU", "RAM", "Ổ cứng SSD", "Card đồ họa"]),
        new("Phụ kiện", ["Tai nghe", "Chuột & bàn phím", "Sạc & cáp"]),
    ];

    /// <summary>The slugs of every seeded category, parents and sub-categories.</summary>
    public static IReadOnlyList<string> CategorySlugs() =>
        Categories.SelectMany(category => category.Children.Prepend(category.Name)).Select(VietnameseText.ToSlug).ToList();

    /// <summary>Builds the products; the same list, value for value, on every call.</summary>
    public static IReadOnlyList<SeedProduct> BuildProducts()
    {
        var faker = new Faker { Random = new Randomizer(RandomSeed) };
        var products = Models.Select(model => Build(model, faker)).ToList();
        products.Add(FlashBuyProduct());
        return products;
    }

    private static SeedProduct Build(Model model, Faker faker)
    {
        var kind = model.Kind;
        var name = $"{model.Prefix ?? kind.Prefix} {model.Brand} {model.Name}";
        var basePrice = faker.Random.Int(kind.MinPrice / 10_000, kind.MaxPrice / 10_000) * 10_000m;
        var specs = kind.Specs(faker).ToDictionary(spec => spec.Key, spec => JsonSerializer.SerializeToElement(spec.Value));
        var request = new ProductRequest(
            Guid.Empty, name, model.Brand, $"{name}: {faker.PickRandom(Taglines)}", specs, model.IsActive);

        var skus = kind.Variants
            .Select(variant => new SkuRequest(
                $"{model.Code}-{variant.Code}",
                variant.Name,
                basePrice + variant.PriceExtra,
                new Dictionary<string, string>(variant.Attributes),
                IsActive: !model.AllSkusInactive && !(model.InactiveVariants ?? []).Contains(variant.Code)))
            .ToList();
        return new SeedProduct(kind.Category, request, skus);
    }

    private static SeedProduct FlashBuyProduct()
    {
        const string name = "Tai nghe Kivo Flash";
        var request = new ProductRequest(
            Guid.Empty, name, "Kivo", $"{name}: phiên bản giới hạn cho chương trình giảm giá chớp nhoáng.",
            new Dictionary<string, JsonElement>
            {
                ["connection"] = JsonSerializer.SerializeToElement("Bluetooth 5.3"),
                ["batteryHours"] = JsonSerializer.SerializeToElement(30),
            });
        var sku = new SkuRequest(
            CatalogSeedCodes.FlashBuySku, "Đen", 490_000m, new Dictionary<string, string> { ["color"] = "Đen" });
        return new SeedProduct("Tai nghe", request, [sku]);
    }

    private static readonly string[] Taglines =
    [
        "thiết kế gọn nhẹ, phù hợp dùng hằng ngày.",
        "hiệu năng ổn định, bảo hành chính hãng 12 tháng.",
        "lựa chọn cân bằng giữa giá và chất lượng.",
        "chất liệu bền, hoàn thiện tỉ mỉ.",
        "tiết kiệm điện, vận hành êm.",
    ];

    // ---- Kinds of product: name prefix, price range (VND), variants and how their specs are picked ----

    private static Dictionary<string, string> Attrs(params (string Key, string Value)[] pairs) =>
        pairs.ToDictionary(pair => pair.Key, pair => pair.Value);

    private static readonly Kind Phone = new(
        "Điện thoại", "Điện thoại", 3_000_000, 28_000_000,
        [
            new("128GB - Đen", "128-BLK", Attrs(("storage", "128GB"), ("color", "Đen")), 0),
            new("128GB - Trắng", "128-WHT", Attrs(("storage", "128GB"), ("color", "Trắng")), 0),
            new("256GB - Đen", "256-BLK", Attrs(("storage", "256GB"), ("color", "Đen")), 2_000_000),
            new("256GB - Xanh", "256-BLU", Attrs(("storage", "256GB"), ("color", "Xanh")), 2_000_000),
        ],
        f => new()
        {
            ["screen"] = f.PickRandom("6,1 inch OLED", "6,4 inch AMOLED", "6,7 inch OLED"),
            ["chip"] = f.PickRandom("NX7", "NX9", "Helix M6"),
            ["batteryMah"] = f.Random.Int(40, 55) * 100,
        });

    private static readonly Kind OfficeLaptop = new(
        "Laptop văn phòng", "Laptop", 12_000_000, 25_000_000,
        [
            new("8GB - 256GB", "8-256", Attrs(("ram", "8GB"), ("storage", "256GB")), 0),
            new("16GB - 512GB", "16-512", Attrs(("ram", "16GB"), ("storage", "512GB")), 3_000_000),
            new("16GB - 1TB", "16-1T", Attrs(("ram", "16GB"), ("storage", "1TB")), 5_000_000),
        ],
        f => new()
        {
            ["cpu"] = f.PickRandom("Helix H5", "Helix H7"),
            ["screenInch"] = f.PickRandom(13.3, 14.0, 15.6),
            ["weightKg"] = f.Random.Int(110, 160) / 100.0,
        });

    private static readonly Kind GamingLaptop = new(
        "Laptop gaming", "Laptop", 22_000_000, 45_000_000,
        [
            new("16GB - 512GB", "16-512", Attrs(("ram", "16GB"), ("storage", "512GB")), 0),
            new("16GB - 1TB", "16-1T", Attrs(("ram", "16GB"), ("storage", "1TB")), 3_000_000),
            new("32GB - 1TB", "32-1T", Attrs(("ram", "32GB"), ("storage", "1TB")), 7_000_000),
        ],
        f => new()
        {
            ["cpu"] = f.PickRandom("Helix H7", "Helix H9"),
            ["gpu"] = f.PickRandom("VX 50", "VX 60", "VX 70"),
            ["refreshHz"] = f.PickRandom(144, 165, 240),
        });

    private static readonly Kind Cpu = new(
        "CPU", "CPU", 2_000_000, 9_000_000,
        [
            new("Hộp", "BOX", Attrs(("package", "Hộp")), 0),
            new("Tray", "TRAY", Attrs(("package", "Tray")), -300_000),
        ],
        f => new()
        {
            ["cores"] = f.PickRandom(6, 8, 12, 16),
            ["baseGhz"] = f.Random.Int(30, 40) / 10.0,
            ["socket"] = "GX5",
        });

    private static readonly Kind Ram = new(
        "RAM", "RAM", 600_000, 1_500_000,
        [
            new("8GB", "8G", Attrs(("capacity", "8GB")), 0),
            new("16GB", "16G", Attrs(("capacity", "16GB")), 600_000),
            new("32GB (2x16GB)", "32G", Attrs(("capacity", "32GB")), 1_500_000),
        ],
        f => new() { ["type"] = "DDR5", ["speedMhz"] = f.PickRandom(5200, 5600, 6000) });

    private static readonly Kind Ssd = new(
        "Ổ cứng SSD", "Ổ cứng SSD", 1_000_000, 2_500_000,
        [
            new("512GB", "512G", Attrs(("capacity", "512GB")), 0),
            new("1TB", "1T", Attrs(("capacity", "1TB")), 800_000),
            new("2TB", "2T", Attrs(("capacity", "2TB")), 2_200_000),
        ],
        f => new() { ["interface"] = "NVMe PCIe 4.0", ["readMbps"] = f.Random.Int(50, 74) * 100 });

    private static readonly Kind GraphicsCard = new(
        "Card đồ họa", "Card đồ họa", 6_000_000, 18_000_000,
        [
            new("8GB", "8G", Attrs(("memory", "8GB")), 0),
            new("12GB", "12G", Attrs(("memory", "12GB")), 3_000_000),
        ],
        f => new() { ["memoryType"] = "GDDR6", ["boostMhz"] = f.Random.Int(22, 28) * 100 });

    private static readonly Kind Headphones = new(
        "Tai nghe", "Tai nghe", 200_000, 2_500_000,
        [
            new("Đen", "BLK", Attrs(("color", "Đen")), 0),
            new("Trắng", "WHT", Attrs(("color", "Trắng")), 0),
            new("Xanh", "BLU", Attrs(("color", "Xanh")), 0),
        ],
        f => new()
        {
            ["connection"] = f.PickRandom("Bluetooth 5.3", "Có dây 3,5 mm"),
            ["batteryHours"] = f.Random.Int(20, 40),
        });

    private static readonly Kind MouseKeyboard = new(
        "Chuột & bàn phím", "Chuột", 150_000, 2_000_000,
        [
            new("Đen", "BLK", Attrs(("color", "Đen")), 0),
            new("Trắng", "WHT", Attrs(("color", "Trắng")), 0),
        ],
        f => new()
        {
            ["connection"] = f.PickRandom("Không dây 2,4 GHz", "Bluetooth", "Có dây USB"),
            ["warrantyMonths"] = f.PickRandom(12, 24),
        });

    private static readonly Kind Charger = new(
        "Sạc & cáp", "Sạc", 100_000, 400_000,
        [
            new("20W - Trắng", "20W", Attrs(("power", "20W"), ("color", "Trắng")), 0),
            new("35W - Trắng", "35W", Attrs(("power", "35W"), ("color", "Trắng")), 150_000),
            new("65W - Đen", "65W", Attrs(("power", "65W"), ("color", "Đen")), 400_000),
        ],
        f => new() { ["ports"] = f.PickRandom(1, 2, 3), ["warrantyMonths"] = f.PickRandom(12, 24) });

    // ---- The products. Code + variant code = SKU code, e.g. NVT-AERO5G-128-BLK ----

    private static readonly Model[] Models =
    [
        new(Phone, "Novatech", "Aero 5G", "NVT-AERO5G", InactiveVariants: ["256-BLU"]),
        new(Phone, "Novatech", "Aero Lite", "NVT-AEROL"),
        new(Phone, "Kivo", "Pulse X", "KIV-PULSEX", InactiveVariants: ["256-BLU"]),
        new(Phone, "Kivo", "Pulse Mini", "KIV-PULSEM"),
        new(Phone, "Zenra", "Edge Pro", "ZEN-EDGEP", InactiveVariants: ["256-BLU"]),
        new(Phone, "Zenra", "Edge", "ZEN-EDGE"),
        new(Phone, "Vexa", "Nova S", "VEX-NOVAS"),
        new(Phone, "Orvio", "One", "ORV-ONE", IsActive: false),

        new(OfficeLaptop, "Orvio", "Book 14", "ORV-BOOK14"),
        new(OfficeLaptop, "Novatech", "Slim 13", "NVT-SLIM13", InactiveVariants: ["16-1T"]),
        new(OfficeLaptop, "Zenra", "Air 15", "ZEN-AIR15"),
        new(OfficeLaptop, "Mekon", "Work 14", "MEK-WORK14"),

        new(GamingLaptop, "Vexa", "Storm 15", "VEX-STORM15"),
        new(GamingLaptop, "Vexa", "Storm 17", "VEX-STORM17", InactiveVariants: ["32-1T"]),
        new(GamingLaptop, "Orvio", "Blaze 16", "ORV-BLAZE16"),
        new(GamingLaptop, "Mekon", "Ember 15", "MEK-EMBER15"),

        new(Cpu, "Vexa", "Helix H5", "VEX-H5"),
        new(Cpu, "Vexa", "Helix H7", "VEX-H7"),
        new(Cpu, "Zenra", "Core Z6", "ZEN-Z6"),
        new(Cpu, "Zenra", "Core Z8", "ZEN-Z8"),

        new(Ram, "Mekon", "Flux DDR5", "MEK-FLUX"),
        new(Ram, "Kivo", "Volt DDR5", "KIV-VOLT"),
        new(Ram, "Orvio", "Wave DDR5", "ORV-WAVE"),

        new(Ssd, "Mekon", "Rapid NVMe", "MEK-RAPID"),
        new(Ssd, "Novatech", "Swift NVMe", "NVT-SWIFT"),
        new(Ssd, "Zenra", "Bolt NVMe", "ZEN-BOLT"),

        new(GraphicsCard, "Vexa", "VX 50", "VEX-VX50"),
        new(GraphicsCard, "Vexa", "VX 60", "VEX-VX60", AllSkusInactive: true), // active, but not a visible product
        new(GraphicsCard, "Vexa", "VX 70", "VEX-VX70"),

        new(Headphones, "Kivo", "Echo", "KIV-ECHO"),
        new(Headphones, "Zenra", "Pods", "ZEN-PODS"),
        new(Headphones, "Orvio", "Bass", "ORV-BASS"),

        new(MouseKeyboard, "Mekon", "Glide", "MEK-GLIDE"),
        new(MouseKeyboard, "Novatech", "Click", "NVT-CLICK"),
        new(MouseKeyboard, "Mekon", "Type K1", "MEK-K1", IsActive: false, Prefix: "Bàn phím"),
        new(MouseKeyboard, "Kivo", "Keys 75", "KIV-KEYS75", Prefix: "Bàn phím"),

        new(Charger, "Novatech", "Charge", "NVT-CHARGE"),
        new(Charger, "Kivo", "Power", "KIV-POWER"),
        new(Charger, "Zenra", "Amp", "ZEN-AMP"),
    ];

    private sealed record Variant(string Name, string Code, Dictionary<string, string> Attributes, decimal PriceExtra);

    private sealed record Kind(
        string Category,
        string Prefix,
        int MinPrice,
        int MaxPrice,
        Variant[] Variants,
        Func<Faker, Dictionary<string, object>> Specs);

    private sealed record Model(
        Kind Kind,
        string Brand,
        string Name,
        string Code,
        bool IsActive = true,
        string[]? InactiveVariants = null,
        bool AllSkusInactive = false,
        string? Prefix = null);
}
