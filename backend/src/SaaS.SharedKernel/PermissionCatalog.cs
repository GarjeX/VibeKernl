namespace SaaS.SharedKernel;

public sealed record PermissionDefinition(string Key, string Module, string Description);

/// <summary>
/// Single source of truth for all Release 1 RBAC permissions ("module.action").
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
                AuditRead
            ],
            ["OrganizationAdmin"] =
            [
                OrgRead, OrgUpdate,
                ScopesRead, ScopesCreate, ScopesUpdate, ScopesDelete,
                MembersRead, MembersRemove,
                InvitationsRead, InvitationsCreate, InvitationsRevoke,
                RolesRead, RolesManage, RolesAssign,
                AuditRead
            ],
            ["Manager"] =
            [
                OrgRead,
                ScopesRead, ScopesCreate, ScopesUpdate,
                MembersRead,
                InvitationsRead, InvitationsCreate,
                RolesRead
            ],
            ["Member"] =
            [
                OrgRead,
                ScopesRead,
                MembersRead
            ],
            ["Viewer"] =
            [
                OrgRead,
                ScopesRead,
                MembersRead
            ]
        };
}
