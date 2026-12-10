using FluentValidation;
using SettleDesk.Domain.Documents;

namespace SettleDesk.Application.Submissions;

public sealed record CreateSubmissionCommand(Guid UserId, string? ContractReference, IReadOnlyList<UploadedFile> Files);

/// <summary>One uploaded file. <see cref="Content"/> must be seekable; the handler reads it from the start.</summary>
public sealed record UploadedFile(string FileName, long Length, Stream Content);

public sealed class CreateSubmissionCommandValidator : AbstractValidator<CreateSubmissionCommand>
{
    public const long MaxFileBytes = 10 * 1024 * 1024;

    public CreateSubmissionCommandValidator()
    {
        RuleFor(c => c.ContractReference).MaximumLength(Submission.ContractReferenceMaxLength);
        RuleFor(c => c.Files)
            .Must(files => files.Count is >= 1 and <= Submission.MaxDocuments)
            .WithName("Files")
            .WithMessage($"Upload between 1 and {Submission.MaxDocuments} documents.");
        RuleForEach(c => c.Files).ChildRules(file =>
        {
            file.RuleFor(f => f.FileName)
                .NotEmpty()
                .MaximumLength(Document.FileNameMaxLength)
                .Must(name => name is not null && name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                .WithMessage("Only PDF files are accepted.");
            file.RuleFor(f => f.Length)
                .GreaterThan(0).WithMessage("The file is empty.")
                .LessThanOrEqualTo(MaxFileBytes).WithMessage("A document can be at most 10 MB.");
        });
    }
}
