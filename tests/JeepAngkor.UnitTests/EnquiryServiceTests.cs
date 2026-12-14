using JeepAngkor.Core.Enquiries;
using Microsoft.Extensions.Logging.Abstractions;


namespace JeepAngkor.UnitTests;

public class EnquiryServiceTests
{
    sealed class FixedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
    static readonly FixedClock Clock = new(new DateTimeOffset(2026, 12, 14, 10, 0, 0, TimeSpan.Zero));

    sealed class FailingNotifier : IEnquiryNotifier
    {
        public Task NotifyAsync(long id, Enquiry enquiry, CancellationToken ct = default) => throw new InvalidOperationException("smtp down");
    }

    static (EnquiryService Service, FakeEnquiryRepository Repo) Create(IEnquiryNotifier? notifier = null)
    {
        var repo = new FakeEnquiryRepository();
        return (new EnquiryService(repo, notifier ?? new NoEnquiryNotifier(), Clock, NullLogger<EnquiryService>.Instance), repo);
    }

    static BookingInput Booking(string? arrival = "20/01/2027", string? departure = "22/01/2027", string? persons = "2") => new()
    {
        Title = "Mr.", FullName = " Sok Dara ", Email = "dara@example.com", Country = "Cambodia", City = "Phnom Penh",
        ArrivalDate = arrival, DepartureDate = departure, Persons = persons, Comment = "សួស្ដី",
    };

    [Theory]
    [InlineData("Mr.", "Cambodia", 0)]
    [InlineData("Sir", "Cambodia", 1)]          // not in the legacy drop-down
    [InlineData("Mr.", "Atlantis", 1)]
    public void Contact_title_and_country_must_come_from_the_legacy_lists(string title, string country, int errors)
    {
        Assert.Equal(errors, EnquiryService.Check(new ContactInput { Title = title, Country = country }).Count);
    }

    [Theory]
    [InlineData("20/01/2027", "22/01/2027", "2", 0)]
    [InlineData("", "", "2", 0)]                  // dates are optional, as in the legacy form
    [InlineData("__/__/____", "__/__/____", "2", 0)]  // untouched date-picker mask
    [InlineData("2027-01-20", "", "2", 1)]        // wrong format
    [InlineData("31/02/2027", "", "2", 1)]        // no such date
    [InlineData("22/01/2027", "20/01/2027", "2", 1)]  // departure before arrival
    [InlineData("01/01/2020", "", "2", 1)]        // in the past
    [InlineData("", "", "0", 1)]
    [InlineData("", "", "100", 1)]
    [InlineData("", "", "two", 1)]
    [InlineData("", "", "-1", 1)]
    public void Booking_rules(string arrival, string departure, string persons, int errors)
    {
        Assert.Equal(errors, Create().Service.Check(Booking(arrival, departure, persons)).Count);
    }

    [Fact]
    public async Task Booking_stores_tour_from_database_and_trims_input()
    {
        var (service, repo) = Create();
        await service.SubmitAsync(Booking(), new TourRef(38, 58, "Angkor Jeep Tour", "$80.00"));
        var e = Assert.Single(repo.Saved);
        Assert.Equal(EnquiryKind.Booking, e.Kind);
        Assert.Equal("Sok Dara", e.FullName);
        Assert.Equal(new DateOnly(2027, 1, 20), e.ArrivalDate);
        Assert.Equal(2, e.Persons);
        Assert.Equal("Angkor Jeep Tour", e.TourName);
        Assert.Equal("$80.00", e.TourPrice);
        Assert.Equal("សួស្ដី", e.Message);                         // Khmer kept as is
        Assert.Equal(Clock.GetUtcNow().UtcDateTime, e.CreatedUtc);
    }

    [Fact]
    public async Task Failing_notification_does_not_lose_the_enquiry()
    {
        var (service, repo) = Create(new FailingNotifier());
        var id = await service.SubmitAsync(new ContactInput
        {
            Title = "Ms.", FullName = "A", Email = "a@example.com", Country = "France", Subject = "Hi",
        });
        Assert.Equal(1, id);
        Assert.Single(repo.Saved);
    }
}
