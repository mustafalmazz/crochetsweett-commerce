using System.Globalization;
using System.Text;
using System.Xml;
using CrochetSweett.Application.Catalog;
using CrochetSweett.Application.Content;
using CrochetSweett.Web.Content;
using CrochetSweett.Web.Seo;
using Microsoft.AspNetCore.Mvc;

namespace CrochetSweett.Web.Controllers;

/// <summary>robots.txt ve sitemap.xml. Adresler dil önekisizdir (kökte durur).</summary>
public sealed class SeoController(ICategoryCatalog categories, IProductCatalog products, ISiteContentService content) : Controller
{
    private const string SitemapNamespace = "http://www.sitemaps.org/schemas/sitemap/0.9";
    private const string XhtmlNamespace = "http://www.w3.org/1999/xhtml";

    [HttpGet("/robots.txt")]
    public IActionResult Robots()
    {
        var text = string.Join(
            '\n',
            "User-agent: *",
            "Disallow: /admin",
            "Disallow: /*/p/*/price",
            "Sitemap: " + HttpContext.Absolute("/sitemap.xml"),
            string.Empty);
        return Content(text, "text/plain", Encoding.UTF8);
    }

    [HttpGet("/sitemap.xml")]
    public async Task<IActionResult> Sitemap(CancellationToken cancellationToken)
    {
        var visible = await categories.ListVisibleAsync("en", cancellationToken);
        var items = await products.ListForSitemapAsync(cancellationToken);

        using var stream = new MemoryStream();
        var settings = new XmlWriterSettings
        {
            Async = true,
            Indent = true,
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        };
        await using (var writer = XmlWriter.Create(stream, settings))
        {
            await writer.WriteStartDocumentAsync();
            writer.WriteStartElement("urlset", SitemapNamespace);
            writer.WriteAttributeString("xmlns", "xhtml", null, XhtmlNamespace);

            WriteGroup(
                writer,
                Url.Action("Index", "Home", new { culture = "en" }),
                Url.Action("Index", "Home", new { culture = "tr" }),
                null);
            WriteGroup(
                writer,
                Url.Action("All", "Catalog", new { culture = "en" }),
                Url.Action("All", "Catalog", new { culture = "tr" }),
                null);

            var site = await content.GetSiteInfoAsync(cancellationToken);
            var pages = new List<SitePage> { SitePage.Contact, SitePage.CustomOrder };
            if (site.HasAbout)
            {
                pages.Insert(0, SitePage.About);
            }

            if (site.HasFaq)
            {
                pages.Add(SitePage.Faq);
            }

            foreach (var page in pages)
            {
                WriteGroup(writer, SitePages.Path(page, "en"), SitePages.Path(page, "tr"), null);
            }

            foreach (var category in visible)
            {
                WriteGroup(
                    writer,
                    Url.Action("Category", "Catalog", new { culture = "en", slug = category.Slug }),
                    Url.Action("Category", "Catalog", new { culture = "tr", slug = category.AlternateSlug }),
                    null);
            }

            foreach (var item in items)
            {
                WriteGroup(
                    writer,
                    Url.Action("Product", "Catalog", new { culture = "en", slug = item.SlugEn }),
                    Url.Action("Product", "Catalog", new { culture = "tr", slug = item.SlugTr }),
                    item.UpdatedAt.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            }

            await writer.WriteEndElementAsync();
            await writer.WriteEndDocumentAsync();
        }

        Response.Headers.CacheControl = "public, max-age=3600";
        return File(stream.ToArray(), "application/xml; charset=utf-8");
    }

    /// <summary>Bir sayfanın iki dil girişi; her girişte iki dilin hreflang bağlantıları ve x-default (en).</summary>
    private void WriteGroup(XmlWriter writer, string? enPath, string? trPath, string? lastModified)
    {
        var en = HttpContext.Absolute(enPath);
        var tr = HttpContext.Absolute(trPath);
        foreach (var location in new[] { en, tr })
        {
            writer.WriteStartElement("url", SitemapNamespace);
            writer.WriteElementString("loc", SitemapNamespace, location);
            if (lastModified is not null)
            {
                writer.WriteElementString("lastmod", SitemapNamespace, lastModified);
            }

            WriteAlternate(writer, "en", en);
            WriteAlternate(writer, "tr", tr);
            WriteAlternate(writer, "x-default", en);
            writer.WriteEndElement();
        }
    }

    private static void WriteAlternate(XmlWriter writer, string hreflang, string href)
    {
        writer.WriteStartElement("link", XhtmlNamespace);
        writer.WriteAttributeString("rel", "alternate");
        writer.WriteAttributeString("hreflang", hreflang);
        writer.WriteAttributeString("href", href);
        writer.WriteEndElement();
    }
}
