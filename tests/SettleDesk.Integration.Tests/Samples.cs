namespace SettleDesk.Integration.Tests;

/// <summary>The generated sample documents, copied next to the test assembly.</summary>
internal static class Samples
{
    public const string BillOfLading = "bill-of-lading-BL-20417.pdf";
    public const string CommercialInvoice = "commercial-invoice-INV-8841.pdf";
    public const string PackingList = "packing-list-PL-5530.pdf";
    public const string Corrupt = "corrupt-invoice.pdf";

    public static byte[] Read(string fileName) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "samples", fileName));
}
