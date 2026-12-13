using SMS.Modules.Tenancy.Models;
using SMS.Shared.Pagination;

namespace SMS.Modules.Tenancy.Services;

public interface ITenancyService
{
    Task<PaginatedResponse<OrganizationListItemModel>> GetOrganizationsAsync(OrganizationFilter filter);
    Task<OrganizationDetailModel?> GetOrganizationByIdAsync(Guid id);
    Task<CreateOrganizationResult> CreateOrganizationWithAdminAsync(CreateOrganizationRequest req, int createdBy);
    Task<bool> UpdateOrganizationAsync(Guid id, UpdateOrganizationRequest req, int modifiedBy);
    Task<bool> PatchStatusAsync(Guid id, bool isActive, int modifiedBy);
    Task<bool> DeactivateOrganizationAsync(Guid id, int modifiedBy);
    Task<bool> PatchPlanAsync(Guid id, string plan, int modifiedBy);
    Task<bool> ApplyPlanTemplateAsync(Guid id, int modifiedBy);
    /// <summary>A51 P7 — the reset to plan defaults with what it added / removed / skipped; null when the organization does not exist.</summary>
    Task<PlanApplyOrgResult?> ApplyPlanTemplateDetailedAsync(Guid id, int modifiedBy);
    /// <summary>What changing the organization's industry would add; nothing is written. Null when there is no such organization.</summary>
    Task<IndustryChangeResult?> PreviewIndustryChangeAsync(Guid id, string? industryType);
    Task<IndustryChangeResult?> ChangeIndustryAsync(Guid id, string? industryType, int modifiedBy);

    Task<List<FeatureDefinitionModel>> GetFeatureCatalogAsync();
    Task<List<PlanFeatureTemplateModel>> GetPlanTemplatesAsync();
    Task<List<OrganizationFeatureModel>> GetOrganizationFeaturesAsync(Guid orgId);
    Task<UpdateFeaturesResult> UpdateFeaturesAsync(Guid orgId, List<FeatureToggleItem> items, int modifiedBy);
}
