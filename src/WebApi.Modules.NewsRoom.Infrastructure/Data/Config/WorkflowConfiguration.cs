using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using soft.square.net.WebApi.Modules.NewsRoom.Core.BindingAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.RoutingAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.Workload;

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data.Config;

/// <summary>The table <c>workflow_bindings</c>: one binding per kind and unit.</summary>
internal sealed class WorkflowBindingConfiguration : IEntityTypeConfiguration<WorkflowBinding>
{
    public void Configure(EntityTypeBuilder<WorkflowBinding> builder)
    {
        builder.ToTable("workflow_bindings");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.TenantId).HasMaxLength(64).IsRequired();
        builder.Property(b => b.Kind).HasMaxLength(WorkflowBinding.KindMaxLength).IsRequired();
        builder.Property(b => b.UnitPath).HasMaxLength(WorkflowBinding.UnitPathMaxLength).IsRequired();
        builder.Property(b => b.DefinitionId).HasMaxLength(WorkflowBinding.DefinitionIdMaxLength).IsRequired();
        builder.Property(b => b.UpdatedBy).HasMaxLength(WorkflowBinding.UserIdMaxLength).IsRequired();
        builder.Property(b => b.Version).IsConcurrencyToken();
        builder.HasIndex(b => new { b.TenantId, b.KindType, b.Kind, b.UnitId }).IsUnique();
    }
}

/// <summary>The table <c>routing_rules</c>. A tenant has few, so they are read together.</summary>
internal sealed class RoutingRuleConfiguration : IEntityTypeConfiguration<RoutingRule>
{
    public void Configure(EntityTypeBuilder<RoutingRule> builder)
    {
        builder.ToTable("routing_rules");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.TenantId).HasMaxLength(64).IsRequired();
        builder.Property(r => r.ContentKind).HasMaxLength(RoutingRule.KindMaxLength).IsRequired();
        builder.Property(r => r.UnitTag).HasMaxLength(RoutingRule.TagMaxLength);
        builder.Property(r => r.UpdatedBy).HasMaxLength(RoutingRule.UserIdMaxLength).IsRequired();
        builder.Property(r => r.Version).IsConcurrencyToken();
        builder.HasIndex(r => new { r.TenantId, r.ContentKind });
    }
}

/// <summary>The table <c>work_items</c> of the workload read model.</summary>
internal sealed class WorkItemRecordConfiguration : IEntityTypeConfiguration<WorkItemRecord>
{
    public void Configure(EntityTypeBuilder<WorkItemRecord> builder)
    {
        builder.ToTable("work_items");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.TenantId).HasMaxLength(64).IsRequired();
        builder.Property(i => i.Module).HasMaxLength(WorkItemRecord.ModuleMaxLength).IsRequired();
        builder.Property(i => i.Type).HasMaxLength(WorkItemRecord.TypeMaxLength).IsRequired();
        builder.Property(i => i.ItemId).HasMaxLength(WorkItemRecord.ItemIdMaxLength).IsRequired();
        builder.Property(i => i.State).HasMaxLength(WorkItemRecord.StateMaxLength);
        builder.Property(i => i.StateKey).HasMaxLength(WorkItemRecord.StateKeyMaxLength).IsRequired();
        builder.Property(i => i.AssigneeKind).HasMaxLength(WorkItemRecord.AssigneeKindMaxLength);
        builder.Property(i => i.AssigneeId).HasMaxLength(WorkItemRecord.AssigneeIdMaxLength);
        builder.Property(i => i.Version).IsConcurrencyToken();
        builder.HasIndex(i => new { i.TenantId, i.Module, i.Type, i.ItemId }).IsUnique();
        builder.HasIndex(i => new { i.TenantId, i.AssigneeId });
    }
}

/// <summary>The table <c>shift_records</c> of the workload read model.</summary>
internal sealed class ShiftRecordConfiguration : IEntityTypeConfiguration<ShiftRecord>
{
    public void Configure(EntityTypeBuilder<ShiftRecord> builder)
    {
        builder.ToTable("shift_records");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.TenantId).HasMaxLength(64).IsRequired();
        builder.Property(s => s.UnitPath).HasMaxLength(ShiftRecord.UnitPathMaxLength);
        builder.Property(s => s.Version).IsConcurrencyToken();
        builder.HasIndex(s => new { s.TenantId, s.ShiftId }).IsUnique();
        builder.HasIndex(s => new { s.TenantId, s.UnitId, s.Closed });
    }
}

/// <summary>The table <c>shift_attendance</c> of the workload read model.</summary>
internal sealed class ShiftAttendanceConfiguration : IEntityTypeConfiguration<ShiftAttendance>
{
    public void Configure(EntityTypeBuilder<ShiftAttendance> builder)
    {
        builder.ToTable("shift_attendance");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.TenantId).HasMaxLength(64).IsRequired();
        builder.Property(a => a.UserId).HasMaxLength(ShiftAttendance.UserIdMaxLength).IsRequired();
        builder.Property(a => a.RoleKeyList).HasMaxLength(ShiftAttendance.RoleKeyListMaxLength);
        builder.Ignore(a => a.RoleKeys);
        builder.Ignore(a => a.Present);
        builder.Property(a => a.Version).IsConcurrencyToken();
        builder.HasIndex(a => new { a.TenantId, a.ShiftId, a.UserId }).IsUnique();
    }
}
