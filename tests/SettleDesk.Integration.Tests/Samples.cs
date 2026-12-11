namespace SettleDesk.Integration.Tests;

/// <summary>The generated sample documents, copied next to the test assembly.</summary>
internal static class Samples
{
    public const string BillOfLading = "bill-of-lading-BL-20417.pdf";
    public const string CommercialInvoice = "commercial-invoice-INV-8841.pdf";
    public const string PackingList = "packing-list-PL-5530.pdf";
    public const string Corrupt = "corrupt-invoice.pdf";

    /// <summary>The folder that holds SettleDesk.slnx, for tests that read files of the repository.</summary>
    public static string RepositoryRoot
    {
        get
        {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            {
                if (File.Exists(Path.Combine(directory.FullName, "SettleDesk.slnx")))
                {
                    return directory.FullName;
                }
            }

            throw new InvalidOperationException("SettleDesk.slnx was not found above the test directory.");
        }
    }

    public static byte[] Read(string fileName) =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "samples", fileName));
}
