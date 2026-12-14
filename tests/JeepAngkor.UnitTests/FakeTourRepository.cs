using JeepAngkor.Core.Content;

namespace JeepAngkor.UnitTests;

/// <summary>Two categories and three items, in a fixed order so the random legacy order does not make tests flaky.</summary>
public sealed class FakeTourRepository : ITourRepository
{
    static readonly TourCategoryRow[] Categories =
    [
        new(58, "Day Jeep Tours in Siem Reap", null, "$80", "day.jpg", null, null),
        new(59, "JEEP RENTAL", null, "$55", "rent.jpg", null, null),
    ];

    static readonly TourItemRow[] Items =
    [
        new(38, 58, "Angkor Jeep Tour", "Day Jeep Tours in Siem Reap", "301224.jpg", "$80.00", "9 hours from $80",
            "<ul><li>Angkor Wat</li></ul><script>alert(1)</script>", "<p>Itinerary 38</p>", "s.jpg", "e.jpg", "t.jpg", "i.jpg"),
        new(41, 58, "Floating Village & Sunset Boat", "Day Jeep Tours in Siem Reap", "f.jpg", "$80-120$", "5 hours",
            "<p>desc 41</p>", "<p>Itinerary 41</p>", "a.jpg", "b.jpg", "c.jpg", "d.jpg"),
        new(43, 59, "Rent a vintage jeep", "JEEP RENTAL", "r.jpg", "$55.00", "Half day Angkor Tour",
            "<p>desc 43</p>", "<p>Itinerary 43</p>", "a.jpg", "b.jpg", "c.jpg", "d.jpg"),
    ];

    public Task<TourCategoryRow?> GetTourCategoryAsync(int id, CancellationToken ct = default) =>
        Task.FromResult(Categories.FirstOrDefault(c => c.Id == id));

    public Task<TourItemRow?> GetTourItemAsync(int id, CancellationToken ct = default) =>
        Task.FromResult(Items.FirstOrDefault(i => i.Id == id));

    public Task<IReadOnlyList<TourItemRow>> GetTourItemsByCategoryAsync(int tourId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<TourItemRow>>([.. Items.Where(i => i.TourId == tourId)]);

    public Task<IReadOnlyList<TourItemRow>> GetRandomTourItemsAsync(int count, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<TourItemRow>>([.. Items.Reverse().Take(count)]);
}
