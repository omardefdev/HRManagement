namespace HRManagement.Documents.Excel;

/// <summary>
/// PLAN-82 (P-4): the sheets by which an agency is brought in, each owned by one service. The names and the headings stand here once: the
/// template prints them and the reader looks for them.
/// </summary>
public static class AgencySheets
{
    public const string Yes = "نعم";
    public const string No = "لا";

    /// <summary>HR.Core: the agency's units.</summary>
    public static class Units
    {
        public const string Code = "code";
        public const string NameAr = "nameAr";
        public const string NameEn = "nameEn";
        public const string ParentCode = "parentCode";

        public static readonly SheetDefinition Sheet = new("الوحدات", "«استيراد البيانات الأولية» في الموارد البشرية",
        [
            new(Code, "رمز الوحدة", Mandatory: true, Width: 16),
            new(NameAr, "الاسم بالعربية", Mandatory: true, Width: 40),
            new(NameEn, "الاسم بالإنكليزية", Width: 32),
            new(ParentCode, "رمز الوحدة الأم", HasList: true, OpenList: true, Width: 32),
        ]);
    }

    /// <summary>HR.Core: the agency's employees.</summary>
    public static class Employees
    {
        public const string NationalId = "nationalId";
        public const string FirstName = "firstName";
        public const string MiddleName = "middleName";
        public const string FamilyName = "familyName";
        public const string Gender = "gender";
        public const string MaritalStatus = "maritalStatus";
        public const string BirthDate = "birthDate";
        public const string HireDate = "hireDate";
        public const string UnitCode = "unitCode";
        public const string JobCode = "jobCode";
        public const string Cadre = "cadre";
        public const string EmploymentType = "employmentType";
        public const string Regime = "regime";
        public const string GradeCode = "gradeCode";
        public const string GradeStart = "gradeStart";
        public const string LoginAccount = "loginAccount";

        public static readonly SheetDefinition Sheet = new("الموظفون", "«استيراد البيانات الأولية» في الموارد البشرية",
        [
            new(NationalId, "الرقم الوطني", Mandatory: true, Width: 18),
            new(FirstName, "الاسم الأول", Mandatory: true),
            new(MiddleName, "الاسم الأوسط"),
            new(FamilyName, "اسم العائلة", Mandatory: true),
            new(Gender, "الجنس", Mandatory: true, HasList: true, Width: 12),
            new(MaritalStatus, "الحالة الاجتماعية", HasList: true, Width: 18),
            new(BirthDate, "تاريخ الميلاد", SheetColumnKind.Date, Mandatory: true, Width: 16),
            new(HireDate, "تاريخ التعيين", SheetColumnKind.Date, Mandatory: true, Width: 16),
            new(UnitCode, "رمز الوحدة", Mandatory: true, HasList: true, OpenList: true, Width: 32),
            new(JobCode, "رمز الوظيفة", Mandatory: true, HasList: true, Width: 32),
            new(Cadre, "الشريحة الوظيفية", HasList: true),
            new(EmploymentType, "نوع التوظيف", HasList: true),
            new(Regime, "نظام الخدمة", Mandatory: true, HasList: true, Width: 40),
            new(GradeCode, "رمز الدرجة", Mandatory: true, HasList: true, Width: 24),
            new(GradeStart, "تاريخ بداية الدرجة", SheetColumnKind.Date, Mandatory: true),
            new(LoginAccount, "حساب دخول", HasList: true, Width: 14),
        ]);
    }

    /// <summary>Payroll: the salary and the bank account of each employee.</summary>
    public static class Pay
    {
        public const string NationalId = "nationalId";
        public const string GradeCode = "gradeCode";
        public const string BaseSalary = "baseSalary";
        public const string AccountNumber = "accountNumber";
        public const string Bank = "bank";
        public const string HolderName = "holderName";

        public static readonly SheetDefinition Sheet = new("الرواتب والحسابات", "«استيراد الرواتب والحسابات» في الرواتب",
        [
            new(NationalId, "الرقم الوطني", Mandatory: true, Width: 18),
            new(GradeCode, "رمز الدرجة", Mandatory: true, HasList: true, Width: 24),
            new(BaseSalary, "الراتب الأساسي", SheetColumnKind.Number, Mandatory: true, Width: 18),
            new(AccountNumber, "رقم الحساب المصرفي", Width: 34),
            new(Bank, "المصرف", HasList: true, OpenList: true, Width: 32),
            new(HolderName, "اسم صاحب الحساب", Width: 32),
        ]);
    }

    /// <summary>Payroll: the bank's word on the accounts that wait for it.</summary>
    public static class BankConfirmation
    {
        public const string AccountNumber = "accountNumber";
        public const string HolderName = "holderName";
        public const string Confirmed = "confirmed";

        public static readonly SheetDefinition Sheet = new("تأكيد المصرف", "«حسابات بانتظار التحقق» في الرواتب",
        [
            new(AccountNumber, "رقم الحساب", Mandatory: true, Width: 34),
            new(HolderName, "اسم صاحب الحساب", Width: 32),
            new(Confirmed, "مؤكَّد", Mandatory: true, HasList: true, Width: 14),
        ]);
    }

    /// <summary>HR.Contracts: the opening leave balances.</summary>
    public static class OpeningBalances
    {
        public const string NationalId = "nationalId";
        public const string LeaveType = "leaveType";
        public const string Year = "year";
        public const string Entitlement = "entitlement";
        public const string Used = "used";

        public static readonly SheetDefinition Sheet = new("الأرصدة الافتتاحية", "«الأرصدة الافتتاحية» في العقود والإجازات",
        [
            new(NationalId, "الرقم الوطني", Mandatory: true, Width: 18),
            new(LeaveType, "نوع الإجازة", Mandatory: true, HasList: true),
            new(Year, "السنة", Mandatory: true, HasList: true, Width: 12),
            new(Entitlement, "الاستحقاق", SheetColumnKind.Number, Mandatory: true, Width: 14),
            new(Used, "المستخدم", SheetColumnKind.Number, Mandatory: true, Width: 14),
        ]);
    }

    public static readonly IReadOnlyList<SheetDefinition> All =
        [Units.Sheet, Employees.Sheet, Pay.Sheet, BankConfirmation.Sheet, OpeningBalances.Sheet];
}
