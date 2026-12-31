using System.ComponentModel.DataAnnotations;
using HRManagement.SharedKernel;
using HRManagement.SharedKernel.Entities;

namespace Auth.Directory.Domain.Entities;

[Display(Name = "مستخدم النظام")]
public class AuthUser : AuditableEntity
{
    [Display(Name = "اسم المستخدم")]
    [Required(ErrorMessage = "اسم المستخدم مطلوب")]
    [AuditRedact]
    public string Username { get; set; } = string.Empty;

    [Display(Name = "البريد الإلكتروني")]
    [Required(ErrorMessage = "البريد الإلكتروني مطلوب")]
    [AuditRedact]
    public string Email { get; set; } = string.Empty;

    [Display(Name = "كلمة المرور (تجزئة)")]
    [Required]
    [AuditRedact]
    public string PasswordHash { get; set; } = string.Empty;

    [Display(Name = "معرّف الموظف")]
    public Guid? EmployeeId { get; set; }

    [Display(Name = "نطاق الوحدة التنظيمية")]
    public Guid? ScopeOrgUnitId { get; set; }

    [Display(Name = "فعّال")]
    public bool IsActive { get; set; } = true;

    [Display(Name = "آخر تسجيل دخول")]
    public DateTime? LastLoginAt { get; set; }

    [Display(Name = "Keycloak User Id")]
    [StringLength(100)]
    public string? KeycloakUserId { get; set; }

    // ── PLAN-62 (SEP-C): the account's life in Keycloak. All nullable: an account from before this plan has none of them, and the
    // previous release runs beside them.

    /// <summary>The Keycloak user of a hire: <see cref="IdpProvisioningStatuses"/>; empty for an account from before PLAN-62.</summary>
    [Display(Name = "حالة التزويد في Keycloak")]
    [StringLength(16)]
    public string? IdpProvisioningStatus { get; set; }

    [Display(Name = "خطأ التزويد")]
    [StringLength(1000)]
    public string? IdpProvisioningError { get; set; }

    [Display(Name = "تاريخ التزويد")]
    public DateTime? IdpProvisionedAt { get; set; }

    /// <summary>PLAN-82 (P-9): the last batch that asked for this login's Keycloak user.</summary>
    [Display(Name = "دفعة التزويد")]
    public Guid? IdpProvisioningBatchId { get; set; }

    /// <summary>When Keycloak confirmed the cut-off: the user disabled and no session left, online or offline.</summary>
    [Display(Name = "تاريخ تعطيل الدخول في Keycloak")]
    public DateTime? IdpDisabledAt { get; set; }

    /// <summary>The separation whose cut-off took this account (it was active then); only its compensation gives it back.</summary>
    [Display(Name = "عُطّل بسبب الفصل")]
    public Guid? IdpDisabledBySeparationId { get; set; }

    /// <summary>The realm roles the cut-off removed (JSON array of names), committed before Keycloak was touched.</summary>
    [Display(Name = "الأدوار المسحوبة")]
    public string? IdpRemovedRolesJson { get; set; }

    public virtual ICollection<AuthToken> Tokens { get; set; } = new List<AuthToken>();

    public virtual ICollection<UserRole> UserRoles { get; set; } = new List<UserRole>();
}
