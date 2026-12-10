using Microsoft.EntityFrameworkCore;
using SettleDesk.Application.Submissions;
using SettleDesk.Domain.Documents;

namespace SettleDesk.Infrastructure.Persistence.Stores;

internal sealed class SubmissionRepository(SettleDeskDbContext db) : ISubmissionRepository
{
    public async Task AddAsync(Submission submission, CancellationToken cancellationToken)
    {
        db.Submissions.Add(submission);
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<Submission?> FindAsync(Guid submissionId, CancellationToken cancellationToken) =>
        db.Submissions.AsNoTracking().Include(s => s.Documents).SingleOrDefaultAsync(s => s.Id == submissionId, cancellationToken);

    public Task<Document?> FindDocumentAsync(Guid documentId, CancellationToken cancellationToken) =>
        db.Documents.AsNoTracking().SingleOrDefaultAsync(d => d.Id == documentId, cancellationToken);
}
