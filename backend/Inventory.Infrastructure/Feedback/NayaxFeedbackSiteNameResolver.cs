using System.Text.Json;
using Inventory.Application.Feedback.Inbox;
using Inventory.Application.Nayax;
using Inventory.Application.Sites;
using Inventory.Application.SupportSessions;
using Inventory.Infrastructure.Nayax;

namespace Inventory.Infrastructure.Feedback;

/// <summary>
/// The site name of the operator inbox's machines (issue #1413), from the existing fleet read path
/// and nothing new: <b>one</b> <see cref="INayaxLynxClient.GetMachinesAsync"/> call for the whole
/// answer, grouped by the <c>CustomerID</c> Nayax identifies a site by, named by the same
/// <see cref="ISiteNameResolver"/> the site dashboard, the commission report and the transaction
/// report use (so no two screens can name one site differently), and mapped back onto the
/// business's own machines through <see cref="INayaxMachineLinkStore"/> - the one way a Nayax
/// machine number becomes a local machine id (AGENTS.md § Nayax integration).
///
/// <para>Nayax publishes no site name of its own: the authoritative <c>GET /v1/machines</c> contract
/// carries <c>MachineID</c>, a nullable <c>MachineName</c> and a nullable <c>CustomerID</c>, which is
/// exactly what <see cref="NayaxMachine"/> models and what this reads. No field is assumed and none
/// is invented.</para>
///
/// <para><strong>Why it is an adapter rather than a use-case composition.</strong> A site exists only
/// in the provider's own data, so the inbox's site column is a live provider read - and the inbox
/// must keep working without it. Every way that read can fail has to be absorbed into "no site
/// name", and the failures include <see cref="NayaxUpstreamException"/>, which lives in this project
/// precisely because it is this project's HTTP client that raises it. Swallowing a failure is only
/// honest where every failure is visible.</para>
///
/// <para><strong>Degradation, not refusal.</strong> A business with no usable connection, a Nayax
/// account that has not granted the fleet read, an upstream error, a transport failure or a malformed
/// payload all answer with no site names at all, so the inbox lists the business's own feedback with
/// <c>site: null</c>. A cancellation is deliberately <em>not</em> absorbed: a caller who navigated
/// away is not a provider failure.</para>
/// </summary>
public sealed class NayaxFeedbackSiteNameResolver : IFeedbackSiteNameResolver
{
    private static readonly IReadOnlyDictionary<long, string> NoSites =
        new Dictionary<long, string>();

    private readonly INayaxLynxClient _nayax;
    private readonly ISiteNameResolver _siteNames;
    private readonly INayaxMachineLinkStore _machineLinks;

    public NayaxFeedbackSiteNameResolver(
        INayaxLynxClient nayax, ISiteNameResolver siteNames, INayaxMachineLinkStore machineLinks)
    {
        _nayax = nayax;
        _siteNames = siteNames;
        _machineLinks = machineLinks;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<long, string>> ResolveAsync(
        IReadOnlyCollection<long> localMachineIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(localMachineIds);

        // Nothing to name, so nothing is read: a page of feedback about no machine costs no Nayax
        // request at all.
        if (localMachineIds.Count == 0) return NoSites;

        List<NayaxMachine> fleet;
        try
        {
            fleet = await _nayax.GetMachinesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure) when (IsProviderFailure(failure))
        {
            return NoSites;
        }

        // A machine with no CustomerID stands at no site and is excluded, exactly as it is in
        // GetSiteSummaries and ListSites - so it carries no site name here either.
        var siteNameByNayaxMachineId = new Dictionary<long, string>();
        foreach (var site in fleet.Where(machine => machine.CustomerID.HasValue).GroupBy(machine => machine.CustomerID!.Value))
        {
            var machines = site.ToList();
            var siteName = _siteNames.Resolve(machines, site.Key);
            foreach (var machine in machines)
            {
                siteNameByNayaxMachineId[machine.MachineID] = siteName;
            }
        }

        if (siteNameByNayaxMachineId.Count == 0) return NoSites;

        // A Nayax machine number this business has recorded on no machine names nothing locally, and
        // is absent from this answer rather than mapped to the machine whose local id happens to be
        // that number (AGENTS.md § Database and migrations, "a provider id is never a local key").
        var localByNayaxMachineId = await _machineLinks
            .GetLocalMachineIdsAsync([.. siteNameByNayaxMachineId.Keys], cancellationToken)
            .ConfigureAwait(false);

        var wanted = localMachineIds as HashSet<long> ?? [.. localMachineIds];
        var sites = new Dictionary<long, string>();
        foreach (var (nayaxMachineId, localMachineId) in localByNayaxMachineId)
        {
            if (wanted.Contains(localMachineId)
                && siteNameByNayaxMachineId.TryGetValue(nayaxMachineId, out var siteName))
            {
                sites[localMachineId] = siteName;
            }
        }

        return sites;
    }

    /// <summary>
    /// Every way the fleet read can fail that leaves the inbox's own data unaffected: an unusable or
    /// plan-excluded connection, a Nayax account that has not granted the read, a support session
    /// that resolves no credentials at all (issue #551), an upstream status, a transport failure and
    /// a payload that is not the documented JSON. A cancellation is none of these and propagates.
    /// </summary>
    private static bool IsProviderFailure(Exception failure) =>
        failure is NayaxNotConnectedException
            or NayaxPermissionNotGrantedException
            or SupportSessionNayaxUnavailableException
            or NayaxUpstreamException
            or HttpRequestException
            or JsonException;
}
