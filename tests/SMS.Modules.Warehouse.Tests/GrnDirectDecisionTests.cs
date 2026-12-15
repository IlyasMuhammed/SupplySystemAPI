using FluentAssertions;
using Hangfire;
using Moq;
using SMS.Modules.Warehouse.Models;
using SMS.Modules.Warehouse.Repositories;
using SMS.Modules.Warehouse.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.WorkflowEngine.Services;
using Xunit;

namespace SMS.Modules.Warehouse.Tests;

// A receipt with no "GRN" approval in progress is decided directly only when it is awaiting approval. A draft, a receipt
// still in QC (confirming QC is what submits the approval) and a closed one answer with the same "no active approval".
public class GrnDirectDecisionTests
{
    private static readonly Guid Uuid = Guid.NewGuid();

    private static (GrnService svc, Mock<IDocumentStatusService> status) Build(string? grnStatus)
    {
        var repo = new Mock<IGrnRepository>();
        repo.Setup(r => r.GetByIdAsync(Uuid)).ReturnsAsync(grnStatus is null ? null : new GrnDetailModel { GrnNumber = "GRN-1", Status = grnStatus });
        var workflow = new Mock<IWorkflowActionService>();
        var noApproval = new NotFoundException("DocumentApproval", Uuid);
        workflow.Setup(w => w.ApproveByDocumentAsync("GRN", Uuid, It.IsAny<int>(), It.IsAny<string?>())).ThrowsAsync(noApproval);
        workflow.Setup(w => w.RejectByDocumentAsync("GRN", Uuid, It.IsAny<int>(), It.IsAny<string>())).ThrowsAsync(noApproval);
        var status = new Mock<IDocumentStatusService>();
        return (new GrnService(repo.Object, workflow.Object, status.Object, new Mock<IBackgroundJobClient>().Object), status);
    }

    [Theory]
    [InlineData("DRAFT")]
    [InlineData("PENDING_QC")]
    [InlineData("REJECTED")]
    [InlineData("APPROVED")]
    public async Task A_receipt_not_awaiting_approval_is_neither_approved_nor_rejected(string grnStatus)
    {
        var (svc, status) = Build(grnStatus);

        await svc.Invoking(s => s.ApproveAsync(Uuid, 1)).Should().ThrowAsync<UnprocessableEntityException>();
        await svc.Invoking(s => s.RejectAsync(Uuid, 1, "no")).Should().ThrowAsync<UnprocessableEntityException>();

        status.Verify(s => s.UpdateStatusAsync(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task A_receipt_awaiting_approval_without_a_workflow_record_is_still_decided_directly()
    {
        var (svc, status) = Build("PENDING_APPROVAL");

        await svc.ApproveAsync(Uuid, 1);
        await svc.RejectAsync(Uuid, 1, "no");

        status.Verify(s => s.UpdateStatusAsync("GRN", Uuid, "APPROVED"), Times.Once);
        status.Verify(s => s.UpdateStatusAsync("GRN", Uuid, "REJECTED"), Times.Once);
    }

    [Fact]
    public async Task A_receipt_that_does_not_exist_is_not_found()
    {
        var (svc, _) = Build(null);

        await svc.Invoking(s => s.ApproveAsync(Uuid, 1)).Should().ThrowAsync<NotFoundException>();
    }
}
