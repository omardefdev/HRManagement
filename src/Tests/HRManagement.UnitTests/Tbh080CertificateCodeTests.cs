using System.Reflection;
using HR.Training.Domain.Enums;
using HR.Training.Domain.Services;
using HR.Training.Infrastructure.Services;

namespace HRManagement.UnitTests;

/// <summary>
/// PLAN-80 (P-8, P-9, D-TBH-10): a certificate's code — the alphabet and the length, no repeat in a large sample, the reading of a typed
/// code; the holder's mask for one-word and many-word names; the pass mark at its edge and its default; the stored statuses; and the public
/// answer's model, which has no member for an id, a score, an agency or a full name.
/// </summary>
public class Tbh080CertificateCodeTests
{
    [Fact]
    public void A_code_is_sixteen_symbols_of_crockfords_alphabet_and_does_not_repeat_in_a_large_sample()
    {
        Assert.Equal(32, CertificateCode.Alphabet.Distinct().Count());
        Assert.DoesNotContain(CertificateCode.Alphabet, c => c is 'I' or 'L' or 'O' or 'U');
        var sample = Enumerable.Range(0, 100_000).Select(_ => CertificateCode.New()).ToList();
        Assert.All(sample, code =>
        {
            Assert.Equal(CertificateCode.Length, code.Length);
            Assert.All(code, c => Assert.Contains(c, CertificateCode.Alphabet));
        });
        Assert.Equal(sample.Count, sample.Distinct(StringComparer.Ordinal).Count());
        // Every symbol is drawn: the generator is not stuck on a few.
        Assert.Equal(32, sample.SelectMany(c => c).Distinct().Count());
    }

    [Fact]
    public void A_code_is_shown_in_four_groups_of_four()
    {
        var code = CertificateCode.New();
        var shown = CertificateCode.Format(code);
        Assert.Matches("^[0-9A-HJKMNP-TV-Z]{4}(-[0-9A-HJKMNP-TV-Z]{4}){3}$", shown);
        Assert.Equal(code, shown.Replace("-", "", StringComparison.Ordinal));
    }

    [Fact]
    public void A_typed_code_is_read_ignoring_case_spaces_and_hyphens_and_anything_else_is_not_a_code()
    {
        var code = CertificateCode.New();
        var shown = CertificateCode.Format(code);
        foreach (var typed in new[] { code, code.ToLowerInvariant(), shown, shown.ToLowerInvariant(), $"  {shown.Replace("-", " ", StringComparison.Ordinal)} " })
        {
            Assert.True(CertificateCode.TryNormalize(typed, out var read), typed);
            Assert.Equal(code, read);
        }

        foreach (var typed in new[] { null, "", "   ", code[..15], code + "0", code[..15] + "O", code[..15] + "U", code[..15] + "I",
                     code[..15] + "?", "CERT-ADM-101-20260612-ABCDEF", new string('0', 65) })
            Assert.False(CertificateCode.TryNormalize(typed, out _), typed ?? "null");
    }

    [Theory]
    [InlineData("محمد", "م***")]
    [InlineData("محمد أحمد الخطيب", "م*** أ*** ا***")]
    [InlineData("  سارة   نور ", "س*** ن***")]
    [InlineData("Ali Hassan", "A*** H***")]
    public void The_holder_is_shown_by_each_words_first_letter(string name, string mask) =>
        Assert.Equal(mask, CertificateCode.MaskName(name));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_name_has_no_mask(string? name) => Assert.Null(CertificateCode.MaskName(name));

    [Theory]
    [InlineData(null, 59.99, false)]
    [InlineData(null, 60, true)]
    [InlineData(75, 74.5, false)]
    [InlineData(75, 75, true)]
    [InlineData(0, 0, true)]
    [InlineData(100, 99.99, false)]
    [InlineData(100, 100, true)]
    public void The_pass_mark_is_the_courses_or_sixty_and_its_edge_passes(int? courseMark, double score, bool passes)
    {
        Assert.Equal(courseMark ?? 60, TrainingPassMark.For(courseMark));
        Assert.Equal(passes, TrainingPassMark.Passes((decimal)score, TrainingPassMark.For(courseMark)));
    }

    [Theory]
    [InlineData(-0.01, false)]
    [InlineData(0, true)]
    [InlineData(100, true)]
    [InlineData(100.01, false)]
    public void A_score_is_out_of_one_hundred(double score, bool valid) => Assert.Equal(valid, TrainingPassMark.IsValidScore((decimal)score));

    [Fact]
    public void The_stored_numbers_of_the_statuses_do_not_move_and_failed_is_not_open()
    {
        Assert.Equal([0, 1, 2, 3, 4],
            new[] { EnrollmentStatus.Enrolled, EnrollmentStatus.Attended, EnrollmentStatus.Completed, EnrollmentStatus.Cancelled, EnrollmentStatus.Failed }
                .Select(s => (int)s));
        Assert.False(TrainingEnrollmentRules.IsOpen(EnrollmentStatus.Failed));
        Assert.Equal([0, 1], new[] { CertificateStatus.Valid, CertificateStatus.Revoked }.Select(s => (int)s));
        Assert.Equal([0, 1], new[] { CertificateKind.Classroom, CertificateKind.ELearning }.Select(s => (int)s));
    }

    [Fact]
    public void The_public_answer_has_no_member_for_an_id_a_score_an_agency_or_a_full_name()
    {
        var members = typeof(PublicCertificateView).GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(p => p.Name).ToList();
        Assert.Equal(["Revoked", "HolderMaskedName", "CourseTitleAr", "IssuedAt"], members);
        Assert.DoesNotContain(members, m => m.Contains("Id", StringComparison.Ordinal) || m.Contains("Score", StringComparison.Ordinal)
            || m.Contains("Tenant", StringComparison.Ordinal) || m.Contains("Agency", StringComparison.Ordinal) || m == "FullName");
    }
}
