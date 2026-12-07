using System.Text.Json;
using Microsoft.Playwright;

namespace ProdMonitor.Checks;

/// <summary>
/// Casas Iluminadas (Cloudflare Worker): map data, host redirects and that admin
/// stays closed. Runs in the real browser context so Bot Fight Mode lets it through.
/// </summary>
public static class CasasIluminadasChecks
{
    public static async Task<List<CheckResult>> RunAsync(
        IBrowserContext context, Func<string, Func<Task<CheckResult>>, Task<CheckResult>> retry)
    {
        return
        [
            await retry("Casas Iluminadas map data loads (/api/houses)",
                () => CheckHousesApiAsync(context)),
            await retry("Casas Iluminadas www redirects to the domain",
                () => CheckRedirectAsync(context, "Casas Iluminadas www redirects to the domain",
                    Targets.CasasWwwUrl)),
            await retry("Casas Iluminadas old workers.dev links reach the domain",
                () => CheckRedirectAsync(context, "Casas Iluminadas old workers.dev links reach the domain",
                    Targets.CasasWorkersDevUrl + "/")),
            await retry("Casas Iluminadas admin requires Cloudflare Access sign-in",
                () => CheckAdminBehindAccessAsync(context)),
            await retry("Casas Iluminadas admin API is closed on workers.dev",
                () => CheckWorkersDevAdminClosedAsync(context)),
        ];
    }

    private static async Task<CheckResult> CheckHousesApiAsync(IBrowserContext context)
    {
        var name = "Casas Iluminadas map data loads (/api/houses)";
        var page = await context.NewPageAsync();
        try
        {
            var resp = await page.GotoAsync(Targets.CasasUrl + "/api/houses",
                new PageGotoOptions { Timeout = 25_000 });
            if (resp is null) return new(name, false, "no response");
            if (resp.Status != 200) return new(name, false, $"HTTP {resp.Status}");

            using var doc = JsonDocument.Parse(await resp.TextAsync());
            if (!doc.RootElement.TryGetProperty("houses", out var houses)
                || houses.ValueKind != JsonValueKind.Array)
                return new(name, false, "no houses array");

            return new(name, true, $"{houses.GetArrayLength()} houses");
        }
        catch (Exception ex) { return new(name, false, ex.Message); }
        finally { await page.CloseAsync(); }
    }

    private static async Task<CheckResult> CheckRedirectAsync(
        IBrowserContext context, string name, string startUrl)
    {
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync(startUrl, new PageGotoOptions
            {
                WaitUntil = WaitUntilState.DOMContentLoaded,
                Timeout = 25_000,
            });
            // workers.dev redirects client-side, so wait for the URL rather than the response.
            await page.WaitForURLAsync(u => new Uri(u).Host == "casasiluminadas.com",
                new PageWaitForURLOptions { Timeout = 15_000 });
            return new(name, true);
        }
        catch (Exception ex) { return new(name, false, $"ended on {page.Url}: {ex.Message}"); }
        finally { await page.CloseAsync(); }
    }

    private static async Task<CheckResult> CheckAdminBehindAccessAsync(IBrowserContext context)
    {
        var name = "Casas Iluminadas admin requires Cloudflare Access sign-in";
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync(Targets.CasasUrl + "/api/admin/stats", new PageGotoOptions
            {
                WaitUntil = WaitUntilState.DOMContentLoaded,
                Timeout = 25_000,
            });
            var host = new Uri(page.Url).Host;
            return host.EndsWith(".cloudflareaccess.com", StringComparison.OrdinalIgnoreCase)
                ? new(name, true)
                : new(name, false, $"not sent to Access sign-in, ended on {host}");
        }
        catch (Exception ex) { return new(name, false, ex.Message); }
        finally { await page.CloseAsync(); }
    }

    private static async Task<CheckResult> CheckWorkersDevAdminClosedAsync(IBrowserContext context)
    {
        var name = "Casas Iluminadas admin API is closed on workers.dev";
        var page = await context.NewPageAsync();
        try
        {
            var resp = await page.GotoAsync(Targets.CasasWorkersDevUrl + "/api/admin/stats",
                new PageGotoOptions { Timeout = 25_000 });
            if (resp is null) return new(name, false, "no response");
            return resp.Status == 403
                ? new(name, true)
                : new(name, false, $"expected 403, got HTTP {resp.Status}");
        }
        catch (Exception ex) { return new(name, false, ex.Message); }
        finally { await page.CloseAsync(); }
    }
}
