using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace JeepAngkor.Web.Pages;

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
[IgnoreAntiforgeryToken]
public class ErrorModel : PageModel
{
    public string? RequestId { get; private set; }
    public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
    public string Heading { get; private set; } = "Sorry, something went wrong";
    public string Message { get; private set; } = "Please try again in a moment.";

    public void OnGet(int? code) => Set(code);
    public void OnPost(int? code) => Set(code);

    void Set(int? code)
    {
        RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;
        if (code == 404)
        {
            Heading = "Page not found";
            Message = "The page you are looking for does not exist.";
        }
        if (code is >= 400 and < 600) Response.StatusCode = code.Value;
    }
}
