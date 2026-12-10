using SettleDesk.Domain.Contracts;
using SettleDesk.Domain.Counterparties;
using SettleDesk.Domain.Deliveries;
using SettleDesk.Domain.Users;

namespace SettleDesk.Infrastructure.Persistence.Seed;

/// <summary>
/// Invented demo data. The running example is contract CTR-1042: 400 bags of green coffee
/// from Santos to Halifax, worth CAD 48,250.00. Ids are fixed so seeding is repeatable.
/// </summary>
public static class SeedData
{
    public static readonly Guid SantosCoffeeId = new("0c0f1a10-0000-4000-8000-000000000001");
    public static readonly Guid HarbourAndGrainId = new("0c0f1a10-0000-4000-8000-000000000002");
    public static readonly Guid NorthshoreBrokerageId = new("0c0f1a10-0000-4000-8000-000000000003");
    public static readonly Guid BluewaterForwardingId = new("0c0f1a10-0000-4000-8000-000000000004");
    public static readonly Guid PrairieMillsId = new("0c0f1a10-0000-4000-8000-000000000005");

    public static readonly Guid Ctr1042Id = new("c0471ac7-0000-4000-8000-000000001042");
    public static readonly Guid Ctr1043Id = new("c0471ac7-0000-4000-8000-000000001043");
    public static readonly Guid Ctr1044Id = new("c0471ac7-0000-4000-8000-000000001044");

    public const string Ctr1042Reference = "CTR-1042";
    public const string AnalystEmail = "marcus@settledesk.test";

    public static IReadOnlyList<Counterparty> Counterparties() =>
    [
        new(SantosCoffeeId, "Santos Coffee Exporters Ltda", CounterpartyType.Supplier, "BR"),
        new(HarbourAndGrainId, "Harbour and Grain Co.", CounterpartyType.Shipper, "CA"),
        new(NorthshoreBrokerageId, "Northshore Brokerage", CounterpartyType.Broker, "CA"),
        new(BluewaterForwardingId, "Bluewater Forwarding", CounterpartyType.Forwarder, "CA"),
        new(PrairieMillsId, "Prairie Mills Cooperative", CounterpartyType.Supplier, "CA"),
    ];

    public static IReadOnlyList<Contract> Contracts() =>
    [
        new(Ctr1042Id, Ctr1042Reference, "Green coffee, Santos NY 2/3", 400m, "bag", 120.625m, "CAD", "CIF",
            SantosCoffeeId, HarbourAndGrainId, new DateOnly(2026, 9, 14)),
        new(Ctr1043Id, "CTR-1043", "Green coffee, Cerrado fine cup", 250m, "bag", 138.40m, "CAD", "FOB",
            SantosCoffeeId, HarbourAndGrainId, new DateOnly(2026, 10, 2)),
        new(Ctr1044Id, "CTR-1044", "Milling wheat, No. 1 CWRS", 1200m, "tonne", 312.50m, "CAD", "FCA",
            PrairieMillsId, HarbourAndGrainId, new DateOnly(2026, 10, 20)),
    ];

    public static IReadOnlyList<Delivery> Deliveries() =>
    [
        new(new Guid("de11fe47-0000-4000-8000-000000000001"), Ctr1042Id, 400m, "Santos", "Halifax", new DateOnly(2026, 11, 18)),
        new(new Guid("de11fe47-0000-4000-8000-000000000002"), Ctr1043Id, 250m, "Santos", "Halifax", new DateOnly(2026, 12, 9)),
        new(new Guid("de11fe47-0000-4000-8000-000000000003"), Ctr1044Id, 600m, "Thunder Bay", "Halifax", new DateOnly(2026, 12, 15)),
        new(new Guid("de11fe47-0000-4000-8000-000000000004"), Ctr1044Id, 600m, "Thunder Bay", "Halifax", new DateOnly(2027, 1, 12)),
    ];

    /// <summary>One user per role. All share the configured demo password.</summary>
    public static IReadOnlyList<User> Users(string passwordHash) =>
    [
        new(new Guid("05e75000-0000-4000-8000-000000000001"), "liam@bluewater.test", "Liam Chen", UserRole.Forwarder, passwordHash, BluewaterForwardingId),
        new(new Guid("05e75000-0000-4000-8000-000000000002"), "priya@northshore.test", "Priya Nair", UserRole.Broker, passwordHash, NorthshoreBrokerageId),
        new(new Guid("05e75000-0000-4000-8000-000000000003"), "sofia@harbourandgrain.test", "Sofia Almeida", UserRole.Shipper, passwordHash, HarbourAndGrainId),
        new(new Guid("05e75000-0000-4000-8000-000000000004"), AnalystEmail, "Marcus Bell", UserRole.Analyst, passwordHash, null),
        new(new Guid("05e75000-0000-4000-8000-000000000005"), "ana@settledesk.test", "Ana Ribeiro", UserRole.Operator, passwordHash, null),
    ];
}
