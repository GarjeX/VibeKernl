namespace SaaS.SharedKernel;

public sealed record PermissionDefinition(string Key, string Module, string Description);

/// <summary>
/// Single source of truth for all RBAC permissions ("module.action").
/// Synced to PostgreSQL permissions table on startup.
/// </summary>
public static class PermissionCatalog
{
    public const string OrgRead = "org.read";
    public const string OrgUpdate = "org.update";

    public const string ScopesRead = "scopes.read";
    public const string ScopesCreate = "scopes.create";
    public const string ScopesUpdate = "scopes.update";
    public const string ScopesDelete = "scopes.delete";

    public const string MembersRead = "members.read";
    public const string MembersRemove = "members.remove";

    public const string InvitationsRead = "invitations.read";
    public const string InvitationsCreate = "invitations.create";
    public const string InvitationsRevoke = "invitations.revoke";

    public const string RolesRead = "roles.read";
    public const string RolesManage = "roles.manage";
    public const string RolesAssign = "roles.assign";

    public const string AuditRead = "audit.read";

    // Release 2 Permissions
    public const string BillingRead = "billing.read";
    public const string BillingManage = "billing.manage";
    public const string UsageRead = "usage.read";
    public const string FlagsRead = "flags.read";
    public const string FlagsManage = "flags.manage";
    public const string NotificationsRead = "notifications.read";
    public const string NotificationsManage = "notifications.manage";

    public const string PlatformOrgsRead = "platform.orgs.read";
    public const string PlatformOrgsManage = "platform.orgs.manage";

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(OrgRead, "org", "View organization profile and settings"),
        new(OrgUpdate, "org", "Update organization name, slug, and settings"),
        new(ScopesRead, "scopes", "View hierarchical sub-scopes"),
        new(ScopesCreate, "scopes", "Create new sub-scopes"),
        new(ScopesUpdate, "scopes", "Rename, move, or archive sub-scopes"),
        new(ScopesDelete, "scopes", "Soft-delete archived sub-scopes"),
        new(MembersRead, "members", "List and inspect organization members"),
        new(MembersRemove, "members", "Remove a member from the organization"),
        new(InvitationsRead, "invitations", "View pending and past organization invitations"),
        new(InvitationsCreate, "invitations", "Send new organization invitations"),
        new(InvitationsRevoke, "invitations", "Resend or cancel pending invitations"),
        new(RolesRead, "roles", "View roles and assigned permissions"),
        new(RolesManage, "roles", "Create, edit, and delete custom roles"),
        new(RolesAssign, "roles", "Assign or revoke roles on memberships"),
        new(AuditRead, "audit", "Query and inspect tenant audit logs"),
        new(BillingRead, "billing", "View subscription plan, invoices, and billing summary"),
        new(BillingManage, "billing", "Manage subscription checkout, upgrades, and cancellations"),
        new(UsageRead, "usage", "View tenant usage counters and quota limits"),
        new(FlagsRead, "flags", "Evaluate and view tenant feature flags"),
        new(FlagsManage, "flags", "Manage tenant feature flag overrides"),
        new(NotificationsRead, "notifications", "View in-app notifications"),
        new(NotificationsManage, "notifications", "Manage notification read status and preferences"),
        new(PlatformOrgsRead, "platform", "Inspect organization status across tenants"),
        new(PlatformOrgsManage, "platform", "Suspend or reactivate organizations")
    ];

    public static IReadOnlyDictionary<string, IReadOnlyList<string>> DefaultTenantRolePermissions { get; } =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["OrganizationOwner"] =
            [
                OrgRead, OrgUpdate,
                ScopesRead, ScopesCreate, ScopesUpdate, ScopesDelete,
                MembersRead, MembersRemove,
                InvitationsRead, InvitationsCreate, InvitationsRevoke,
                RolesRead, RolesManage, RolesAssign,
                AuditRead,
                BillingRead, BillingManage, UsageRead,
                FlagsRead, FlagsManage,
                NotificationsRead, NotificationsManage
            ],
            ["OrganizationAdmin"] =
            [
                OrgRead, OrgUpdate,
                ScopesRead, ScopesCreate, ScopesUpdate, ScopesDelete,
                MembersRead, MembersRemove,
                InvitationsRead, InvitationsCreate, InvitationsRevoke,
                RolesRead, RolesManage, RolesAssign,
                AuditRead,
                BillingRead, BillingManage, UsageRead,
                FlagsRead, FlagsManage,
                NotificationsRead, NotificationsManage
            ],
            ["Manager"] =
            [
                OrgRead,
                ScopesRead, ScopesCreate, ScopesUpdate,
                MembersRead,
                InvitationsRead, InvitationsCreate,
                RolesRead,
                UsageRead, FlagsRead,
                NotificationsRead, NotificationsManage
            ],
            ["Member"] =
            [
                OrgRead,
                ScopesRead,
                MembersRead,
                FlagsRead,
                NotificationsRead, NotificationsManage
            ],
            ["Viewer"] =
            [
                OrgRead,
                ScopesRead,
                MembersRead,
                FlagsRead,
                NotificationsRead
            ]
        };
}
