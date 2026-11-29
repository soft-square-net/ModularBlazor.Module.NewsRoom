using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostProjectAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.PostWorkflowAggregate;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data.Config;

/// <summary>
/// The table <c>post_projects</c>. The id is made by the domain. Optional strings are nullable columns (Oracle stores ""
/// as null). A project refers to its proposal, which cannot be deleted once approved.
/// </summary>
internal sealed class PostProjectConfiguration : IEntityTypeConfiguration<PostProject>
{
    public void Configure(EntityTypeBuilder<PostProject> builder)
    {
        builder.ToTable("post_projects");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).ValueGeneratedNever();

        builder.Property(p => p.TenantId).HasMaxLength(64).IsRequired();
        builder.Property(p => p.ProposalAuthorId).HasMaxLength(DataSchemaConstants.UserIdLength).IsRequired();
        builder.Property(p => p.ProposalUnitPath).HasMaxLength(Proposal.UnitPathMaxLength).IsRequired();
        builder.Property(p => p.Title).HasMaxLength(Proposal.TitleMaxLength).IsRequired();
        builder.Property(p => p.PostKind).HasMaxLength(PostProject.PostKindMaxLength).IsRequired();
        builder.Property(p => p.SectionPath).HasMaxLength(Proposal.UnitPathMaxLength).IsRequired();
        builder.Property(p => p.CategoryList).HasMaxLength(Proposal.CategoryListMaxLength).IsRequired();
        builder.Ignore(p => p.Categories);
        builder.Ignore(p => p.DraftPending);
        builder.Ignore(p => p.IsFinal);
        builder.Property(p => p.StateReason).HasMaxLength(PostProject.ReasonMaxLength);
        builder.Property(p => p.ApprovedBy).HasMaxLength(DataSchemaConstants.UserIdLength).IsRequired();
        builder.Property(p => p.ApprovalNote).HasMaxLength(PostProject.ReasonMaxLength);
        builder.Property(p => p.PostPublicId).HasMaxLength(PostProject.PostPublicIdMaxLength);
        builder.Property(p => p.DraftBy).HasMaxLength(DataSchemaConstants.UserIdLength);
        builder.Property(p => p.DraftError).HasMaxLength(PostProject.ErrorMaxLength);
        builder.Property(p => p.PressId).HasMaxLength(PostWorkflow.PressIdMaxLength);
        builder.Property(p => p.WorkflowDefinitionId).HasMaxLength(PostWorkflow.DefinitionIdMaxLength);
        builder.Property(p => p.WorkflowName).HasMaxLength(PostWorkflow.NameMaxLength);
        builder.Property(p => p.WorkflowNameAr).HasMaxLength(PostWorkflow.NameMaxLength);
        builder.Property(p => p.PostKey).HasMaxLength(PostProject.PostKeyMaxLength);
        builder.Property(p => p.Version).IsConcurrencyToken();

        builder.HasOne<Proposal>().WithMany().HasForeignKey(p => p.ProposalId).OnDelete(DeleteBehavior.Restrict);

        // Content's events and the workflow find a project by its post; the boards by state and by proposal.
        builder.HasIndex(p => new { p.TenantId, p.PostId });
        // A post is one project's only. Null until there is a draft; every engine lets several rows have no key
        // (SQL Server by the index's filter).
        builder.HasIndex(p => p.PostKey).IsUnique();
        builder.HasIndex(p => new { p.TenantId, p.State });
        builder.HasIndex(p => new { p.TenantId, p.ProposalId });
    }
}
