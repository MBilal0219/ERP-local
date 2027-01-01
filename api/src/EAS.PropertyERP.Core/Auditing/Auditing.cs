using EAS.PropertyERP.Core.Tenancy;

namespace EAS.PropertyERP.Core.Auditing;

public static class AuditActions
{
    public const string LoginSuccess = "auth.login.success";
    public const string LoginFailure = "auth.login.failure";
    public const string TenantSelected = "auth.tenant.selected";
    public const string TenantSwitched = "auth.tenant.switched";
    public const string Logout = "auth.logout";
    public const string LogoutAll = "auth.logout_all";
    public const string SessionRevoked = "auth.session.revoked";
    public const string SessionsRevokedOthers = "auth.sessions.revoked_others";
    public const string RefreshReuseDetected = "auth.refresh.reuse_detected";
    public const string PasswordChanged = "auth.password.changed";
    public const string PasswordSetByAdmin = "user.password.set_by_admin";
    public const string PasswordResetRequested = "auth.password.reset_requested";
    public const string PasswordReset = "auth.password.reset";
    public const string InviteAccepted = "auth.invite.accepted";

    // M03 — user & role management (tenant AuditLog)
    public const string UserInvited = "user.invited";
    public const string UserInviteResent = "user.invite.resent";
    public const string UserRolesChanged = "user.roles.changed";
    public const string UserAccessChanged = "user.access.changed";
    public const string UserMenuChanged = "user.menu.changed";
    public const string MenuTemplateSaved = "menu.template.saved";
    public const string MenuTemplateDeleted = "menu.template.deleted";
    public const string MenuTemplateApplied = "menu.template.applied";
    public const string MenuPublished = "menu.published";
    public const string MenuRoleLayoutRemoved = "menu.role-layout.removed";
    public const string UserDeactivated = "user.deactivated";
    public const string UserReactivated = "user.reactivated";
    public const string UserRemoved = "user.removed";
    public const string RoleCreated = "role.created";
    public const string RoleUpdated = "role.updated";
    public const string RoleDeleted = "role.deleted";

    // ERP module 02 — company setup
    public const string BranchCreated = "branch.created";
    public const string BranchUpdated = "branch.updated";
    public const string BranchDeleted = "branch.deleted";
    public const string UserBranchesChanged = "user.branches.changed";
    public const string ModuleEnabled = "tenant.module.enabled";
    public const string ModuleDisabled = "tenant.module.disabled";
    public const string ReceivesNewModulesChanged = "tenant.modules.receives_new.changed";

    // ERP module 03 — accounts
    public const string AccountCreated = "account.created";
    public const string AccountUpdated = "account.updated";
    public const string AccountMoved = "account.moved";
    public const string AccountDeleted = "account.deleted";
    public const string AccountMappingChanged = "account.mapping.changed";
    public const string TaxSettingsChanged = "tax.settings.changed";
    public const string TaxRateAdded = "tax.rate.added";
    public const string TaxRateDeleted = "tax.rate.deleted";
    public const string BranchDefaultCashChanged = "branch.default_cash.changed";
    public const string AccountReordered = "account.reordered";
    public const string AccountControlChanged = "account.control.changed";
    public const string AccountStructureMigrated = "account.structure.migrated";
    public const string AccountsRecoded = "account.structure.recoded";
    public const string AccountMasterChanged = "account.master.changed";
    public const string PartyCreated = "party.created";
    public const string PartyUpdated = "party.updated";
    public const string PartyDeleted = "party.deleted";
    public const string VoucherPosted = "voucher.posted";
    public const string VoucherReversed = "voucher.reversed";
    public const string ChequeReceived = "cheque.received";
    public const string ChequeIssued = "cheque.issued";
    public const string ChequeStatusChanged = "cheque.status.changed";
    public const string SeriesCreated = "series.created";
    public const string SeriesUpdated = "series.updated";
    public const string SeriesDeleted = "series.deleted";
    public const string MeasureUnitCreated = "measure.unit.created";
    public const string MeasureUnitUpdated = "measure.unit.updated";
    public const string MeasureUnitDeleted = "measure.unit.deleted";
    public const string ProductCategoryCreated = "product.category.created";
    public const string ProductCategoryUpdated = "product.category.updated";
    public const string ProductCategoryDeleted = "product.category.deleted";
    public const string ProductFamilyCreated = "product.family.created";
    public const string ProductFamilyUpdated = "product.family.updated";
    public const string ProductFamilyDeleted = "product.family.deleted";
    public const string ProductCreated = "product.created";
    public const string ProductUpdated = "product.updated";
    public const string ProductDeleted = "product.deleted";
    public const string ProductsImported = "product.imported";
    public const string VariantAttributeCreated = "product.variant_attribute.created";
    public const string VariantAttributeUpdated = "product.variant_attribute.updated";
    public const string VariantAttributeDeleted = "product.variant_attribute.deleted";
    public const string MeasureCombinationCreated = "measure.combination.created";
    public const string MeasureCombinationUpdated = "measure.combination.updated";
    public const string MeasureCombinationDeleted = "measure.combination.deleted";
    public const string ProductVariantsSaved = "product.variants.saved";
    public const string ProductsCombined = "product.combined";
    public const string BarcodeAdded = "barcode.added";
    public const string BarcodeChanged = "barcode.changed";
    public const string BarcodesGenerated = "barcode.generated";
    public const string BarcodeSettingsChanged = "barcode.settings.changed";
    public const string LabelTemplateSaved = "label.template.saved";
    public const string LabelTemplateDeleted = "label.template.deleted";
    public const string PrinterSaved = "label.printer.saved";
    public const string PrinterDeleted = "label.printer.deleted";
    public const string LabelsPrinted = "label.printed";
    public const string CompanyLogoChanged = "company.logo.changed";
    public const string LetterheadSaved = "print.letterhead.saved";
    public const string PrintSettingsSaved = "print.settings.saved";
    public const string PrintReportSaved = "print.report.saved";
    public const string PrintReportDeleted = "print.report.deleted";
    public const string ProductBomCreated = "product.bom.created";
    public const string ProductBomUpdated = "product.bom.updated";
    public const string ProductBomActivated = "product.bom.activated";
    public const string ProductBomDeleted = "product.bom.deleted";
    public const string StoreCreated = "stock.store.created";
    public const string StoreUpdated = "stock.store.updated";
    public const string StoreDeleted = "stock.store.deleted";
    public const string StockDocumentPosted = "stock.document.posted";
    public const string PurchaseSaved = "purchase.saved";
    public const string PurchaseDeleted = "purchase.deleted";
    public const string PurchasePosted = "purchase.posted";
    public const string PurchaseCancelled = "purchase.cancelled";
    public const string PurchaseUnposted = "purchase.unposted";
    public const string PurchaseReweighed = "purchase.reweighed";
    public const string PurchaseOrderSaved = "purchase_order.saved";
    public const string PurchaseOrderDeleted = "purchase_order.deleted";
    public const string PurchaseOrderClosed = "purchase_order.closed";
    public const string ProductionPlanned = "production.planned";
    public const string ProductionDeleted = "production.deleted";
    public const string ProductionIssued = "production.issued";
    public const string ProductionCompleted = "production.completed";
    public const string ProductionCancelled = "production.cancelled";
    public const string SaleSaved = "sale.saved";
    public const string SaleDeleted = "sale.deleted";
    public const string SalePosted = "sale.posted";
    public const string SaleCancelled = "sale.cancelled";
    public const string SalesSettingsChanged = "sales.settings.changed";
    public const string GeneralSettingsChanged = "settings.general.changed";
    public const string PricePolicySaved = "sales.pricepolicy.saved";
    public const string PricePolicyDeleted = "sales.pricepolicy.deleted";
    public const string InventorySettingsChanged = "inventory.settings.changed";
    public const string FormDesignChanged = "form.design.changed";
    public const string FiscalYearCreated = "fiscal.year.created";
    public const string FiscalYearClosed = "fiscal.year.closed";
    public const string FiscalYearReopened = "fiscal.year.reopened";
    public const string FiscalPeriodLocked = "fiscal.period.locked";
    public const string FiscalPeriodUnlocked = "fiscal.period.unlocked";

    // M01 — platform (PlatformAuditLog)
    public const string TenantCreated = "tenant.created";
    public const string TenantUpdated = "tenant.updated";
    public const string TenantSuspended = "tenant.suspended";
    public const string TenantReactivated = "tenant.reactivated";
    public const string TenantDeleted = "tenant.deleted";
    public const string OrganizationCreated = "organization.created";
    public const string OrganizationUpdated = "organization.updated";
    public const string OrganizationDeleted = "organization.deleted";
    public const string OwnerInviteResent = "tenant.owner.invite_resent";
    public const string OwnerAccessReset = "tenant.owner.access_reset";
    public const string PlatformAdminSeeded = "platform.admin.seeded";
    public const string BackupSettingsChanged = "platform.backup.settings_changed";
    public const string BackupStarted = "platform.backup.started";
    public const string BackupDeleted = "platform.backup.deleted";
    public const string BackupDriveConnected = "platform.backup.drive_connected";
    public const string BackupDriveDisconnected = "platform.backup.drive_disconnected";
}

/// <summary>Tenant-owned audit trail (RLS protected).</summary>
public class AuditLog : ITenantOwned
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid? UserId { get; set; }
    public Guid? ImpersonatorUserId { get; set; }
    public string Action { get; set; } = default!;
    public string? EntityType { get; set; }
    public Guid? EntityId { get; set; }
    public string? ChangesJson { get; set; }
    public string? Ip { get; set; }
    public string? UserAgent { get; set; }
    public DateTimeOffset At { get; set; }
}

/// <summary>Global audit trail: super-admin actions and auth events not tied to a tenant (e.g. failed login).</summary>
public class PlatformAuditLog
{
    public Guid Id { get; set; }
    public Guid? TenantId { get; set; }
    public Guid? UserId { get; set; }
    public string Action { get; set; } = default!;
    public string? EntityType { get; set; }
    public Guid? EntityId { get; set; }
    public string? ChangesJson { get; set; }
    public string? Ip { get; set; }
    public string? UserAgent { get; set; }
    public DateTimeOffset At { get; set; }
}

public sealed record AuditEntry(
    string Action,
    Guid? TenantId,
    Guid? UserId,
    string? EntityType = null,
    Guid? EntityId = null,
    object? Changes = null,
    Guid? SubjectTenantId = null);   // PlatformAuditLog only: which tenant a platform action concerns

/// <summary>
/// Writes AuditLog when TenantId is set (inside that tenant's context) or
/// PlatformAuditLog when TenantId is null. Captures IP / User-Agent of the request.
/// Never pass passwords, tokens or other secrets in Changes.
/// </summary>
public interface IAuditLogger
{
    Task WriteAsync(AuditEntry entry, CancellationToken ct = default);
}
