using System.Text;
using Ledge.Ext.Wallet;
using Ledge.Sdk;

namespace Ledge.Tests;

public class SecurityQuestionTests
{
    const int Fast = 1_000;
    static readonly string[] Q = { "First school?", "First pet?", "My own question?" };
    static readonly string[] A = { "St. Mary's", "Tommy", "Blue Bicycle" };
    static byte[] Secret => Encoding.UTF8.GetBytes("the-data-key-32-bytes-long......");

    [Theory]
    [InlineData(3)] [InlineData(2)] [InlineData(1)]
    public void RightAnswersOpenWithTheChosenCount(int needed)
    {
        var l = SecurityQuestions.Create(Q, A, needed, 24, Secret, Fast);
        Assert.Equal(needed switch { 3 => 1, 2 => 3, _ => 3 }, l.Wraps.Count);
        Assert.Equal(Secret, SecurityQuestions.Open(l, A));
        // only `needed` answers given
        var some = new string?[] { A[0], needed >= 2 ? A[1] : null, needed >= 3 ? A[2] : null };
        Assert.Equal(Secret, SecurityQuestions.Open(l, some));
        if (needed > 1) Assert.Null(SecurityQuestions.Open(l, new string?[] { A[0], null, null }));
    }

    [Fact]
    public void AnswersIgnoreCaseSpacesAndEndPunctuation()
    {
        var l = SecurityQuestions.Create(Q, A, 3, 24, Secret, Fast);
        Assert.Equal(Secret, SecurityQuestions.Open(l, new[] { "  st. MARY'S ", "tommy!", "blue   bicycle" }));
        Assert.Null(SecurityQuestions.Open(l, new[] { "St Marys", "Tommy", "Blue Bicycle" }));
    }

    [Fact]
    public void WrongAnswerDoesNotOpenAndNothingPlainIsStored()
    {
        var l = SecurityQuestions.Create(Q, A, 2, 24, Secret, Fast);
        Assert.Null(SecurityQuestions.Open(l, new[] { "x1", "x2", "x3" }));
        var json = System.Text.Json.JsonSerializer.Serialize(l);
        foreach (var a in A) Assert.DoesNotContain(SecurityQuestions.Normalize(a), json.ToLowerInvariant());
        Assert.DoesNotContain("the-data-key", json);
    }

    [Fact]
    public void ProblemsAndDelayLimits()
    {
        Assert.NotNull(SecurityQuestions.Problem(Q, new[] { "a", "Tommy", "Blue" }, 3));             // too short
        Assert.NotNull(SecurityQuestions.Problem(Q, new[] { "same", "Same", "x y" }, 3));            // duplicate answers
        Assert.NotNull(SecurityQuestions.Problem(Q, A, 4));
        Assert.Null(SecurityQuestions.Problem(Q, A, 1));
        Assert.Equal(3, SecurityQuestions.Create(Q, A, 3, 1, Secret, Fast).DelayHours);
        Assert.Equal(48, SecurityQuestions.Create(Q, A, 3, 99, Secret, Fast).DelayHours);
        var r = new QuestionRequest { StartedUtc = new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc), DelayHours = 3 };
        Assert.False(r.IsReady(r.StartedUtc.AddHours(2.9)));
        Assert.True(r.IsReady(r.StartedUtc.AddHours(3)));
        Assert.True(r.IsExpired(r.StartedUtc.AddHours(3).AddDays(8)));
    }

    [Fact]
    public void WalletOpensWithQuestionsAndKeepsTheMasterPassword()
    {
        var f = Path.Combine(Path.GetTempPath(), "ledge-wallet-q-" + Guid.NewGuid().ToString("N") + ".vault");
        var (v, _) = VaultCrypto.Create(f, "correct horse battery", Encoding.UTF8.GetBytes("entries"), 100_000);
        v.SetQuestions(Q, A, 3, 3, "correct horse battery");
        v.Dispose();
        var file = VaultCrypto.Read(f);
        Assert.NotNull(file.Questions);
        Assert.DoesNotContain("correct horse", File.ReadAllText(f));
        var key = SecurityQuestions.Open(file.Questions!, A)!;
        using var opened = VaultCrypto.OpenWithKey(f, key)!;
        Assert.Equal("entries", Encoding.UTF8.GetString(opened.ReadData()));
        Assert.Equal("correct horse battery", opened.MasterPassword());
        opened.ChangePassword("a whole new passphrase 9");
        Assert.Equal("a whole new passphrase 9", opened.MasterPassword());
        opened.RemoveQuestions();
        Assert.Null(VaultCrypto.Read(f).Questions);
        Assert.Null(opened.MasterPassword());
    }
}
