using Inventory.Application.Access;
using Inventory.Application.Imports;
using InventoryApi.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Identity.Web.Resource;

namespace InventoryApi.Controllers;

/// <summary>
/// The Dashboard's "Import your Nayax sales history" reminder (issue #1354): its state, and
/// "Don't remind me", which dismisses it for the whole business.
///
/// <para>Both carry <c>Imports.Run</c>, the capability the sales file import itself requires: the
/// reminder's only action is to open that import, so an Operator, who may not run it, is refused with
/// the ordinary <c>403</c>. Neither carries a plan requirement - a business whose plan does not
/// include the sales file import is answered <c>shown: false</c> rather than refused, because "you do
/// not need reminding" is the true answer - and dismissing is allowed whatever the plan. The dismissal
/// is a write, so a read-only support session is refused it.</para>
/// </summary>
[ApiController]
[Route("api/imports/sales-history-reminder")]
[Authorize]
[RequiredScope("access_as_user")]
[RequireCapability(Capability.ImportsRun)]
public sealed class SalesHistoryReminderController : ControllerBase
{
    private readonly GetSalesHistoryReminder _get;
    private readonly DismissSalesHistoryReminder _dismiss;

    public SalesHistoryReminderController(GetSalesHistoryReminder get, DismissSalesHistoryReminder dismiss)
    {
        _get = get;
        _dismiss = dismiss;
    }

    /// <summary>Whether the reminder is eligible, and when each of its two facts was recorded.</summary>
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<SalesHistoryReminderState>> Get(CancellationToken cancellationToken) =>
        Ok(await _get.Handle(cancellationToken));

    /// <summary>
    /// Dismisses the reminder for every member of the business. A repeat dismissal is a successful
    /// no-op that keeps the first one's member and instant.
    /// </summary>
    [HttpPost("dismiss")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Dismiss(CancellationToken cancellationToken)
    {
        await _dismiss.Handle(cancellationToken);
        return NoContent();
    }
}
