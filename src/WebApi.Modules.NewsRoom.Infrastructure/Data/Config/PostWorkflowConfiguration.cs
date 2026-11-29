using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostWorkflowAggregate;

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data.Config;

/// <summary>
/// The table <c>post_workflows</c>: the workflows listed per post kind and press. <c>DefaultKey</c> is set on a default
/// only, so its unique index allows one default per kind and press.
/// </summary>
internal sealed class PostWorkflowConfiguration : IEntityTypeConfiguration<PostWorkflow>
{
    public void Configure(EntityTypeBuilder<PostWorkflow> builder)
    {
        builder.ToTable("post_workflows");
        builder.HasKey(w => w.Id);
        builder.Property(w => w.TenantId).HasMaxLength(64).IsRequired();
        builder.Property(w => w.PostKind).HasMaxLength(PostWorkflow.PostKindMaxLength).IsRequired();
        builder.Property(w => w.PressId).HasMaxLength(PostWorkflow.PressIdMaxLength).IsRequired();
        builder.Property(w => w.DefinitionId).HasMaxLength(PostWorkflow.DefinitionIdMaxLength).IsRequired();
        builder.Property(w => w.Name).HasMaxLength(PostWorkflow.NameMaxLength).IsRequired();
        builder.Property(w => w.NameAr).HasMaxLength(PostWorkflow.NameMaxLength);
        builder.Property(w => w.DefaultKey).HasMaxLength(PostWorkflow.DefaultKeyMaxLength);
        builder.Property(w => w.UpdatedBy).HasMaxLength(PostWorkflow.UserIdMaxLength).IsRequired();
        builder.Property(w => w.Version).IsConcurrencyToken();
        builder.Ignore(w => w.IsSystem);
        builder.Ignore(w => w.IsDefault);
        builder.Ignore(w => w.Choosable);
        builder.HasIndex(w => new { w.TenantId, w.PostKind });
        builder.HasIndex(w => w.DefaultKey).IsUnique();
    }
}
