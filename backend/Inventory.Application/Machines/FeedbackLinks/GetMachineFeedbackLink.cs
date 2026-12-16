namespace Inventory.Application.Machines.FeedbackLinks;

/// <summary>Reads one machine's feedback link (issue #1411).</summary>
public sealed class GetMachineFeedbackLink
{
    private readonly IMachineFeedbackLinkStore _store;

    public GetMachineFeedbackLink(IMachineFeedbackLinkStore store)
    {
        _store = store;
    }

    public Task<MachineFeedbackLinkView?> Handle(long machineId, CancellationToken cancellationToken) =>
        _store.GetAsync(machineId, cancellationToken);
}
