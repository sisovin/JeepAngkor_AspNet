using System.Collections.Concurrent;
using JeepAngkor.Core.Enquiries;

namespace JeepAngkor.UnitTests;

public sealed class FakeEnquiryRepository : IEnquiryRepository
{
    long _next;
    public ConcurrentQueue<Enquiry> Saved { get; } = new();

    public Task<long> AddAsync(Enquiry enquiry, CancellationToken ct = default)
    {
        Saved.Enqueue(enquiry);
        return Task.FromResult(Interlocked.Increment(ref _next));
    }
}
