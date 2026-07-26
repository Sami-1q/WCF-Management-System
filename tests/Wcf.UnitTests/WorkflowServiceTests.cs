using Wcf.Core;
using Xunit;

namespace Wcf.UnitTests;

public sealed class WorkflowServiceTests
{
    private readonly WorkflowService _workflow = new();

    [Theory]
    [InlineData(WorkflowStatusCodes.Draft, WorkflowStatusCodes.Submitted)]
    [InlineData(WorkflowStatusCodes.Submitted, WorkflowStatusCodes.UnderReview)]
    [InlineData(WorkflowStatusCodes.UnderReview, WorkflowStatusCodes.PendingItApproval)]
    [InlineData(WorkflowStatusCodes.PendingItApproval, WorkflowStatusCodes.Approved)]
    [InlineData(WorkflowStatusCodes.PendingItApproval, WorkflowStatusCodes.Rejected)]
    [InlineData(WorkflowStatusCodes.PendingItApproval, WorkflowStatusCodes.MoreInformationRequired)]
    [InlineData(WorkflowStatusCodes.MoreInformationRequired, WorkflowStatusCodes.UnderReview)]
    [InlineData(WorkflowStatusCodes.Approved, WorkflowStatusCodes.InProgress)]
    [InlineData(WorkflowStatusCodes.InProgress, WorkflowStatusCodes.Completed)]
    public void Allows_expected_transition(string from, string to) => Assert.True(_workflow.CanTransition(from, to));

    [Theory]
    [InlineData(WorkflowStatusCodes.Draft, WorkflowStatusCodes.Approved)]
    [InlineData(WorkflowStatusCodes.Submitted, WorkflowStatusCodes.Completed)]
    [InlineData(WorkflowStatusCodes.Rejected, WorkflowStatusCodes.UnderReview)]
    [InlineData(WorkflowStatusCodes.Completed, WorkflowStatusCodes.Draft)]
    [InlineData(WorkflowStatusCodes.Cancelled, WorkflowStatusCodes.Submitted)]
    public void Rejects_invalid_transition(string from, string to) => Assert.False(_workflow.CanTransition(from, to));

    [Theory]
    [InlineData(WorkflowStatusCodes.Rejected)]
    [InlineData(WorkflowStatusCodes.Completed)]
    [InlineData(WorkflowStatusCodes.Cancelled)]
    public void Terminal_statuses_have_no_next_step(string status) => Assert.Empty(_workflow.AllowedTransitions(status));
}
