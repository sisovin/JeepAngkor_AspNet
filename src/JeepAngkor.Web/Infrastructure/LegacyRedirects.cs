namespace JeepAngkor.Web.Infrastructure;

/// <summary>
/// D2: old Web Forms URLs answer GET/HEAD with 301 to the clean URL, keeping the query string unchanged
/// (tour.aspx?id=58&amp;title=x.html → /tour?id=58&amp;title=x.html). Matching ignores case, as IIS did.
/// Other methods (POST…) are never redirected; they fall through to the normal 404.
/// </summary>
public sealed class LegacyRedirectMiddleware(RequestDelegate next)
{
    static readonly Dictionary<string, string> Map = new(StringComparer.OrdinalIgnoreCase)
    {
        ["/Default.aspx"] = "/",
        ["/index.aspx"] = "/",
        ["/our-family.aspx"] = "/our-family",
        ["/video.aspx"] = "/video",
        ["/photo-gallery.aspx"] = "/photo-gallery",
        ["/contact-us.aspx"] = "/contact-us",
        ["/tour.aspx"] = "/tour",
        ["/tour-detail.aspx"] = "/tour-detail",
        ["/booking.aspx"] = "/booking",
        // S4: admin login and home (the rest of /login/Administrator/*.aspx follows in S5).
        ["/login"] = "/admin/login",
        ["/login/"] = "/admin/login",
        ["/login/Default.aspx"] = "/admin/login",
        ["/login/Administrator"] = "/admin",
        ["/login/Administrator/"] = "/admin",
        ["/login/Administrator/Default.aspx"] = "/admin",
        ["/login/Administrator/MemberShip_ChangePassword.aspx"] = "/admin/change-password",
        // S5: admin content pages of the menu.
        ["/login/Administrator/home_top.aspx"] = "/admin/header",
        ["/login/Administrator/Home_Body.aspx"] = "/admin/content/home-body",
        ["/login/Administrator/Home_right1.aspx"] = "/admin/content/home-tripadvisor",
        ["/login/Administrator/Home_right2.aspx"] = "/admin/content/home-description",
        ["/login/Administrator/Home_right3.aspx"] = "/admin/content/footer-visitor",
        ["/login/Administrator/Home_Tuch.aspx"] = "/admin/content/footer-get-touch",
        ["/login/Administrator/home_contact.aspx"] = "/admin/content/footer-contact",
        ["/login/Administrator/Home_Award.aspx"] = "/admin/content/footer-award",
        ["/login/Administrator/Family_Body.aspx"] = "/admin/content/family-body",
        ["/login/Administrator/Family_right.aspx"] = "/admin/content/family-right",
        ["/login/Administrator/Video_Body.aspx"] = "/admin/content/video-body",
        ["/login/Administrator/Video_left.aspx"] = "/admin/content/video-left",
        ["/login/Administrator/Video_right.aspx"] = "/admin/content/video-right",
        ["/login/Administrator/Contact_Body.aspx"] = "/admin/content/contact-body",
        ["/login/Administrator/Contact_left.aspx"] = "/admin/content/contact-map",
        ["/login/Administrator/Homepageseo.aspx"] = "/admin/seo",
        ["/login/Administrator/Homemaincontact.aspx"] = "/admin/main-contact",
        ["/login/Administrator/Homecontact_show.aspx"] = "/admin/main-contact",
        ["/login/Administrator/Homeslide_show.aspx"] = "/admin/slides",
        ["/login/Administrator/Homeslide_insert.aspx"] = "/admin/slides/new",
        ["/login/Administrator/photo_Show.aspx"] = "/admin/photos",
        ["/login/Administrator/photo_Insert.aspx"] = "/admin/photos/new",
        ["/login/Administrator/tour_show.aspx"] = "/admin/tours",
        ["/login/Administrator/tour_insert.aspx"] = "/admin/tours/new",
    };

    // S5: legacy admin URLs whose ?id= (and &tourid=) become part of the new path. {0} = id, {1} = tourid.
    static readonly Dictionary<string, string> IdMap = new(StringComparer.OrdinalIgnoreCase)
    {
        ["/login/Administrator/Homeslide_Update.aspx"] = "/admin/slides/{0}/edit",
        ["/login/Administrator/Homeslide_Delete.aspx"] = "/admin/slides/{0}/delete",
        ["/login/Administrator/photo_Update.aspx"] = "/admin/photos/{0}/edit",
        ["/login/Administrator/photo_Delete.aspx"] = "/admin/photos/{0}/delete",
        ["/login/Administrator/tour_Update.aspx"] = "/admin/tours/{0}/edit",
        ["/login/Administrator/tour_Delete.aspx"] = "/admin/tours/{0}/delete",
        ["/login/Administrator/tours_insert.aspx"] = "/admin/tours/{0}/packages/new",
        ["/login/Administrator/tours_Update.aspx"] = "/admin/tours/{0}/packages/{1}/edit",
        ["/login/Administrator/tours_Update_photo.aspx"] = "/admin/tours/{0}/packages/{1}/photos",
        ["/login/Administrator/tours_Delete.aspx"] = "/admin/tours/{0}/packages/{1}/delete",
    };

    public static string? Target(PathString path, QueryString query)
    {
        if (!path.HasValue)
        {
            return null;
        }
        if (Map.TryGetValue(path.Value!, out var to))
        {
            return to + query.ToUriComponent();
        }
        if (IdMap.TryGetValue(path.Value!, out var pattern))
        {
            // Only whole numbers are accepted; anything else is not redirected (404), so no input reaches the Location header.
            var q = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(query.Value);
            static int? Int(Microsoft.Extensions.Primitives.StringValues v) =>
                v.Count == 1 && int.TryParse(v[0], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : null;
            var id = Int(q.TryGetValue("id", out var a) ? a : default);
            var tourId = Int(q.TryGetValue("tourid", out var b) ? b : default);
            if (id is null || (pattern.Contains("{1}", StringComparison.Ordinal) && tourId is null))
            {
                return null;
            }
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, pattern, id, tourId);
        }
        return null;
    }

    public Task InvokeAsync(HttpContext context)
    {
        if ((HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method))
            && Target(context.Request.Path, context.Request.QueryString) is { } target)
        {
            // Target is built from a fixed table plus the original query: it is always a local path (no open redirect).
            context.Response.StatusCode = StatusCodes.Status301MovedPermanently;
            context.Response.Headers.Location = context.Request.PathBase + target;
            return Task.CompletedTask;
        }
        return next(context);
    }
}
