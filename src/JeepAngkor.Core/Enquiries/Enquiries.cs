using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.Extensions.Logging;

namespace JeepAngkor.Core.Enquiries;

/// <summary>Contact form (contact-us.aspx). Field names on the page stay e_title, e_fullname, … as in the legacy form.</summary>
public sealed class ContactInput
{
    [Required(ErrorMessage = "Please select your title.")]
    public string? Title { get; set; }

    [Required(ErrorMessage = "Please enter your full name."), StringLength(100, ErrorMessage = "Full name is too long.")]
    public string? FullName { get; set; }

    [Required(ErrorMessage = "Please enter your email address."), EmailAddress(ErrorMessage = "Please enter a valid email address."),
     StringLength(150, ErrorMessage = "Email address is too long.")]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Please select your nationality.")]
    public string? Country { get; set; }

    [Required(ErrorMessage = "Please enter a subject."), StringLength(150, ErrorMessage = "Subject is too long.")]
    public string? Subject { get; set; }

    [StringLength(4000, ErrorMessage = "Your detail is too long (4000 characters at most).")]
    public string? Comment { get; set; }

    /// <summary>Honeypot: hidden from people; bots fill it.</summary>
    public string? Website { get; set; }
}

/// <summary>Booking form (booking.aspx). Tour name and price are never taken from the browser (the legacy hidden fields).</summary>
public sealed class BookingInput
{
    [Required(ErrorMessage = "Please select your title.")]
    public string? Title { get; set; }

    [Required(ErrorMessage = "Please enter your full name."), StringLength(100, ErrorMessage = "Full name is too long.")]
    public string? FullName { get; set; }

    [Required(ErrorMessage = "Please enter your email address."), EmailAddress(ErrorMessage = "Please enter a valid email address."),
     StringLength(150, ErrorMessage = "Email address is too long.")]
    public string? Email { get; set; }

    [Required(ErrorMessage = "Please select your nationality.")]
    public string? Country { get; set; }

    [Required(ErrorMessage = "Please enter your city."), StringLength(100, ErrorMessage = "City is too long.")]
    public string? City { get; set; }

    /// <summary>dd/MM/yyyy, as the legacy date picker writes it. Optional, as in the legacy form.</summary>
    public string? ArrivalDate { get; set; }

    public string? DepartureDate { get; set; }

    [Required(ErrorMessage = "Please enter the number of persons."), StringLength(10)]
    public string? Persons { get; set; }

    [StringLength(4000, ErrorMessage = "Your travel detail is too long (4000 characters at most).")]
    public string? Comment { get; set; }

    public string? Website { get; set; }
}

public enum EnquiryKind { Contact, Booking }

public sealed record Enquiry(
    EnquiryKind Kind, string Title, string FullName, string Email, string Country, string? Subject, string? City,
    DateOnly? ArrivalDate, DateOnly? DepartureDate, int? Persons, string? Message,
    int? TourItemId, int? TourCategoryId, string? TourName, string? TourPrice, DateTime CreatedUtc);

public interface IEnquiryRepository
{
    Task<long> AddAsync(Enquiry enquiry, CancellationToken ct = default);
}

/// <summary>Sends a notice about a new enquiry. The default does nothing; SMTP is used only when configured.</summary>
public interface IEnquiryNotifier
{
    Task NotifyAsync(long id, Enquiry enquiry, CancellationToken ct = default);
}

public sealed class NoEnquiryNotifier : IEnquiryNotifier
{
    public Task NotifyAsync(long id, Enquiry enquiry, CancellationToken ct = default) => Task.CompletedTask;
}

/// <summary>A field error to show next to the input (key = the input property name).</summary>
public sealed record FieldError(string Field, string Message);

public sealed record TourRef(int ItemId, int CategoryId, string TourName, string TourPrice);

/// <summary>D3: the legacy forms did nothing on submit. They are now validated, stored and (optionally) notified.</summary>
public sealed partial class EnquiryService(IEnquiryRepository repo, IEnquiryNotifier notifier, TimeProvider clock, ILogger<EnquiryService> log)
{
    public const int MaxPersons = 99;
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>Rules DataAnnotations cannot express. Empty list = valid.</summary>
    public static IReadOnlyList<FieldError> Check(ContactInput i)
    {
        var e = new List<FieldError>();
        if (i.Title is not null && !EnquiryOptions.IsTitle(i.Title)) e.Add(new(nameof(i.Title), "Please select your title."));
        if (i.Country is not null && !EnquiryOptions.IsCountry(i.Country)) e.Add(new(nameof(i.Country), "Please select your nationality."));
        return e;
    }

    public IReadOnlyList<FieldError> Check(BookingInput i)
    {
        var e = new List<FieldError>();
        if (i.Title is not null && !EnquiryOptions.IsTitle(i.Title)) e.Add(new(nameof(i.Title), "Please select your title."));
        if (i.Country is not null && !EnquiryOptions.IsCountry(i.Country)) e.Add(new(nameof(i.Country), "Please select your nationality."));
        var arrival = ParseDate(i.ArrivalDate, out var arrivalOk);
        var departure = ParseDate(i.DepartureDate, out var departureOk);
        if (!arrivalOk) e.Add(new(nameof(i.ArrivalDate), "Arrival date must be a date like 25/12/2027."));
        if (!departureOk) e.Add(new(nameof(i.DepartureDate), "Departure date must be a date like 25/12/2027."));
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (arrival is { } a && a < today.AddDays(-1)) e.Add(new(nameof(i.ArrivalDate), "Arrival date cannot be in the past."));
        if (arrival is { } a2 && departure is { } d && d < a2) e.Add(new(nameof(i.DepartureDate), "Departure date must be on or after the arrival date."));
        if (i.Persons is not null && !TryPersons(i.Persons, out _))
            e.Add(new(nameof(i.Persons), $"Number of persons must be a whole number from 1 to {MaxPersons}."));
        return e;
    }

    /// <summary>Stores the enquiry and returns its id; a failing notifier is logged and does not lose the enquiry.</summary>
    public async Task<long> SubmitAsync(ContactInput i, CancellationToken ct = default)
    {
        var enquiry = new Enquiry(EnquiryKind.Contact, i.Title!, Clean(i.FullName)!, Clean(i.Email)!, i.Country!, Clean(i.Subject),
            null, null, null, null, Clean(i.Comment), null, null, null, null, clock.GetUtcNow().UtcDateTime);
        return await SaveAndNotifyAsync(enquiry, ct);
    }

    public async Task<long> SubmitAsync(BookingInput i, TourRef tour, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(tour);
        TryPersons(i.Persons, out var persons);
        var enquiry = new Enquiry(EnquiryKind.Booking, i.Title!, Clean(i.FullName)!, Clean(i.Email)!, i.Country!, null, Clean(i.City),
            ParseDate(i.ArrivalDate, out _), ParseDate(i.DepartureDate, out _), persons, Clean(i.Comment),
            tour.ItemId, tour.CategoryId, tour.TourName, tour.TourPrice, clock.GetUtcNow().UtcDateTime);
        return await SaveAndNotifyAsync(enquiry, ct);
    }

    async Task<long> SaveAndNotifyAsync(Enquiry enquiry, CancellationToken ct)
    {
        var id = await repo.AddAsync(enquiry, ct);
        LogStored(log, id, enquiry.Kind);
        try
        {
            await notifier.NotifyAsync(id, enquiry, ct);
        }
#pragma warning disable CA1031 // The enquiry is already stored; a mail failure must not turn into an error page.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogNotifyFailed(log, ex, id);
        }
        return id;
    }

    /// <summary>The legacy date picker uses format d/m/Y with an input mask; an untouched mask is "__/__/____".</summary>
    public static DateOnly? ParseDate(string? value, out bool ok)
    {
        ok = true;
        var v = value?.Trim();
        if (string.IsNullOrEmpty(v) || v == "__/__/____") return null;
        if (DateOnly.TryParseExact(v, ["dd/MM/yyyy", "d/M/yyyy"], Invariant, DateTimeStyles.None, out var d)) return d;
        ok = false;
        return null;
    }

    static bool TryPersons(string? value, out int? persons)
    {
        persons = null;
        if (!int.TryParse(value?.Trim(), NumberStyles.None, Invariant, out var n) || n < 1 || n > MaxPersons) return false;
        persons = n;
        return true;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Enquiry {EnquiryId} ({Kind}) stored")]
    static partial void LogStored(ILogger logger, long enquiryId, EnquiryKind kind);

    [LoggerMessage(Level = LogLevel.Error, Message = "Enquiry {EnquiryId} stored but the notification failed")]
    static partial void LogNotifyFailed(ILogger logger, Exception ex, long enquiryId);

    static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
