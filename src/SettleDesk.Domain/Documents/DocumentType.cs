namespace SettleDesk.Domain.Documents;

/// <summary>The kind of trade document. Unknown until extraction has read the file.</summary>
public enum DocumentType
{
    Unknown = 0,
    BillOfLading = 1,
    CommercialInvoice = 2,
    PackingList = 3,
}
