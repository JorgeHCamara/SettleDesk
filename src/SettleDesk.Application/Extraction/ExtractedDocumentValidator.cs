using FluentValidation;
using SettleDesk.Contracts.Documents;
using SettleDesk.Domain.Documents;

namespace SettleDesk.Application.Extraction;

/// <summary>The schema every extractor's output must meet before it is stored or matched.</summary>
public sealed class ExtractedDocumentValidator : AbstractValidator<ExtractedDocument>
{
    public ExtractedDocumentValidator()
    {
        RuleFor(d => d.DocumentType)
            .Must(type => Enum.TryParse<DocumentType>(type, ignoreCase: false, out var parsed) && parsed != DocumentType.Unknown)
            .WithMessage("DocumentType must be BillOfLading, CommercialInvoice or PackingList.");
        RuleFor(d => d.DocumentReference).NotEmpty().MaximumLength(64);
        RuleFor(d => d.ContractReference).NotEmpty().MaximumLength(Submission.ContractReferenceMaxLength);
        RuleFor(d => d.Quantity).NotNull().GreaterThan(0);
        RuleFor(d => d.QuantityUnit).NotEmpty().MaximumLength(16);
        RuleFor(d => d.GrossWeightKg).GreaterThan(0).When(d => d.GrossWeightKg is not null);
        RuleFor(d => d.NetWeightKg).GreaterThan(0).When(d => d.NetWeightKg is not null);
        RuleFor(d => d.Currency).Matches("^[A-Z]{3}$").When(d => d.Currency is not null);

        When(d => d.DocumentType == nameof(DocumentType.CommercialInvoice), () =>
        {
            RuleFor(d => d.Currency).NotEmpty();
            RuleFor(d => d.TotalAmount).NotNull().GreaterThan(0);
            RuleFor(d => d.Parties.Seller).NotEmpty().WithName("Parties.Seller");
            RuleFor(d => d.Parties.Buyer).NotEmpty().WithName("Parties.Buyer");
        });
    }
}
