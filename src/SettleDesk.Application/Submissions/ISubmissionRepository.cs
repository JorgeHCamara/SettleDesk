using SettleDesk.Domain.Documents;

namespace SettleDesk.Application.Submissions;

public interface ISubmissionRepository
{
    Task AddAsync(Submission submission, CancellationToken cancellationToken);

    Task<Submission?> FindAsync(Guid submissionId, CancellationToken cancellationToken);

    Task<Document?> FindDocumentAsync(Guid documentId, CancellationToken cancellationToken);
}
