using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SMS.WorkflowEngine.Data;
using SMS.WorkflowEngine.Domain;
using SMS.WorkflowEngine.Tests.Helpers;
using Xunit;

namespace SMS.WorkflowEngine.Tests;

/// <summary>The check between receiving goods and stock can be switched off and on without losing the organization's own steps.</summary>
public class WorkflowSwitchTests
{
    [Fact]
    public async Task Off_then_on_gives_back_the_definition_the_organization_had()
    {
        using var db = DbFactory.Create();
        db.WorkflowDefinitions.Add(new WorkflowDefinition { InterfaceCode = "GRN", Description = "Our own steps", IsActive = true, OrganizationId = db.TenantContext.OrganizationId });
        db.WorkflowDefinitions.Add(new WorkflowDefinition { InterfaceCode = "GRN", Description = "An older version", IsActive = false, OrganizationId = db.TenantContext.OrganizationId });
        db.WorkflowDefinitions.Add(new WorkflowDefinition { InterfaceCode = "PO", Description = "Orders", IsActive = true, OrganizationId = db.TenantContext.OrganizationId });
        await db.SaveChangesAsync();
        var audit = new WorkflowSwitch(db);
        (await audit.IsReceiptAuditOnAsync()).Should().BeTrue();

        await audit.SetReceiptAuditAsync(false);
        (await audit.IsReceiptAuditOnAsync()).Should().BeFalse();
        (await db.WorkflowDefinitions.SingleAsync(d => d.InterfaceCode == "PO")).IsActive.Should().BeTrue();

        await audit.SetReceiptAuditAsync(true);
        var active = await db.WorkflowDefinitions.Where(d => d.IsActive && d.InterfaceCode == "GRN").ToListAsync();
        active.Should().ContainSingle().Which.Description.Should().Be("Our own steps");
        (await db.WorkflowDefinitions.CountAsync(d => d.IsActive && d.InterfaceCode == "GRN_QC")).Should().Be(1);
    }
}
