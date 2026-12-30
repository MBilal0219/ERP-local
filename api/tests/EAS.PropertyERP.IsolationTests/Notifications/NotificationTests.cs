using System.Text.Json;
using EAS.PropertyERP.Core.Modules;
using EAS.PropertyERP.Core.Notifications;
using EAS.PropertyERP.IsolationTests.Harness;

namespace EAS.PropertyERP.IsolationTests.Notifications;

/// <summary>The bell's wording: every audited action becomes one readable line.</summary>
public sealed class NotificationCatalogTests
{
    [Fact(DisplayName = "Notification text: actor, verb, record and link; deletes warn and have no link; sign-ins are skipped")]
    public void Describe()
    {
        var id = Guid.NewGuid();
        var text = NotificationCatalog.Describe("series.created", "DocumentSeries", id, """{"Name":"Shop receipts"}""", "Ali");
        Assert.StartsWith("Ali added", text.Title);
        Assert.Contains("Shop receipts", text.Title);
        Assert.Equal("/app/settings/numbering", text.Link);
        Assert.Equal(NotificationKind.Info, text.KindForOthers);

        var gone = NotificationCatalog.Describe("product.deleted", "Product", id, null, "Ali");
        Assert.Equal(NotificationKind.Warning, gone.KindForOthers);
        Assert.Null(gone.Link);
        Assert.NotNull(gone.Permission);

        // Daily work: a posted bill stays out of others' bells; a cancelled one reaches them.
        Assert.Null(NotificationCatalog.Describe("sale.posted", "SaleInvoice", id, null, "Ali").Permission);
        Assert.NotNull(NotificationCatalog.Describe("sale.cancelled", "SaleInvoice", id, null, "Ali").Permission);

        Assert.True(NotificationCatalog.IsSkipped("auth.login"));
        Assert.False(NotificationCatalog.IsSkipped("series.created"));

        var changed = NotificationCatalog.Describe("series.updated", "DocumentSeries", id, """{"before":{"Name":"Old"},"after":{"Name":"New"}}""", "Ali");
        Assert.Equal("Ali changed numbering series New", changed.Title);
    }
}

/// <summary>The bell through the API: who hears about an action, reading, and tenant isolation.</summary>
[Collection(ApiCollection.Name)]
public sealed class NotificationTests(ApiFactory factory)
{
    private readonly TestData data = new(factory);

    private async Task<AuthClient> LoginAsync(string email)
    {
        var client = new AuthClient(factory.CreateApiClient());
        Assert.Equal(200, (await client.LoginAsync(email)).Status);
        return client;
    }

    private static object Series(string prefix) =>
        new { branchId = (Guid?)null, documentType = "CPV", name = $"Bell {prefix}", prefix, digits = 5, reset = "FiscalYear", isActive = false };

    private static List<JsonElement> Items(ApiResult r) => r.Body.GetProperty("items").EnumerateArray().ToList();

    [Fact(DisplayName = "Bell: an action reaches other members who may see it (unread); the actor and members who may not see it get nothing")]
    public async Task FanOut()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Accounts);
        var admin = await data.MemberWithRoleAsync(t.A.Id, "Admin", "nadia");
        var viewer = await data.MemberWithRoleAsync(t.A.Id, "Viewer", "vic");
        var owner = await LoginAsync(t.OwnerA.Email!);

        var created = await owner.PostAsync("/api/series", Series("BELL-{FY}-"));
        Assert.Equal(201, created.Status);
        var seriesId = created.Str("id");

        // The page toasted it: the actor's bell stays quiet.
        Assert.DoesNotContain(Items(await owner.GetAsync("/api/notifications")), n => n.GetProperty("entityId").GetString() == seriesId);

        var adminClient = await LoginAsync(admin.Email!);
        var forAdmin = await adminClient.GetAsync("/api/notifications?unread=true");
        var item = Items(forAdmin).Single(n => n.GetProperty("entityId").GetString() == seriesId);
        Assert.StartsWith("owner-a added", item.GetProperty("title").GetString());
        Assert.Equal("owner-a", item.GetProperty("actorName").GetString());
        Assert.Equal(JsonValueKind.Null, item.GetProperty("readAt").ValueKind);
        Assert.True((await adminClient.GetAsync("/api/notifications/unread-count")).Body.GetProperty("count").GetInt32() >= 1);

        var viewerClient = await LoginAsync(viewer.Email!);   // Viewer lacks Settings.Manage
        Assert.DoesNotContain(Items(await viewerClient.GetAsync("/api/notifications")), n => n.GetProperty("entityId").GetString() == seriesId);

        // Opening the bell clears the badge (unseen) but keeps the line unread; the next line counts again.
        static (int Count, int Unseen) Counts(ApiResult r) => (r.Body.GetProperty("count").GetInt32(), r.Body.GetProperty("unseen").GetInt32());
        var unread = Counts(await adminClient.GetAsync("/api/notifications/unread-count")).Count;
        Assert.Equal(204, (await adminClient.PostAsync("/api/notifications/seen")).Status);
        Assert.Equal((unread, 0), Counts(await adminClient.GetAsync("/api/notifications/unread-count")));
        Assert.Equal(201, (await owner.PostAsync("/api/series", Series("SEEN-{FY}-"))).Status);
        Assert.Equal((unread + 1, 1), Counts(await adminClient.GetAsync("/api/notifications/unread-count")));

        // Reading: one, then all; someone else's id is not found.
        var id = item.GetProperty("id").GetString();
        Assert.Equal(404, (await viewerClient.PostAsync($"/api/notifications/{id}/read")).Status);
        Assert.Equal(204, (await adminClient.PostAsync($"/api/notifications/{id}/read")).Status);
        Assert.DoesNotContain(Items(await adminClient.GetAsync("/api/notifications?unread=true")), n => n.GetProperty("id").GetString() == id);
        Assert.Equal(200, (await adminClient.PostAsync("/api/notifications/read-all")).Status);
        Assert.Equal(0, (await adminClient.GetAsync("/api/notifications/unread-count")).Body.GetProperty("count").GetInt32());
    }

    [Fact(DisplayName = "Bell: a failed save adds nothing (the page toasted it); other tenants see nothing")]
    public async Task FailuresAndIsolation()
    {
        var t = await data.TwoTenantsAsync();
        await data.EnableModuleAsync(t.A.Id, ErpModules.Accounts);
        var owner = await LoginAsync(t.OwnerA.Email!);

        var bad = await owner.PostAsync("/api/series", Series("BAD-{MM}-"));   // {MM} needs a monthly reset
        Assert.Equal(400, bad.Status);
        Assert.DoesNotContain(Items(await owner.GetAsync("/api/notifications")), n => n.GetProperty("action").GetString() == "request.failed");

        // The same user in tenant B (Both) sees nothing from A; B's owner neither.
        await owner.PostAsync("/api/series", Series("ISO-{FY}-"));
        var ownerB = await LoginAsync(t.OwnerB.Email!);
        Assert.DoesNotContain(Items(await ownerB.GetAsync("/api/notifications")), n => n.GetProperty("title").GetString()!.Contains("ISO"));
    }
}
