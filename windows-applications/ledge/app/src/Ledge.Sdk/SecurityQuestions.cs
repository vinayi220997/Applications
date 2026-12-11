using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Ledge.Sdk;

/// <summary>
/// Security questions that can open a secret (2.9), used by the Password Wallet and by Ledge backups.
/// The answers are never stored. For every allowed set of answers (all of them, or any 2, or any 1, as the user chose)
/// a key is made from those answers with PBKDF2-SHA256 and the secret is sealed with it (AES-256-GCM). Opening needs
/// the right answers to that many questions.
/// </summary>
public sealed class QuestionLock
{
    public List<string> Questions { get; set; } = new();
    /// <summary>How many answers must be right to open it (1 to the number of questions).</summary>
    public int Needed { get; set; } = 3;
    /// <summary>Hours to wait between the first right answers and the second, before it opens (3 to 48).</summary>
    public int DelayHours { get; set; } = 24;
    public string Salt { get; set; } = "";
    public int Iterations { get; set; } = SecurityQuestions.Iterations;
    public List<QuestionWrap> Wraps { get; set; } = new();
}

public sealed class QuestionWrap
{
    /// <summary>Which questions' answers make this key (indexes into <see cref="QuestionLock.Questions"/>).</summary>
    public List<int> Indexes { get; set; } = new();
    public string Sealed { get; set; } = "";
}

public static class SecurityQuestions
{
    public const int Iterations = 600_000;
    public const int MinDelayHours = 3, MaxDelayHours = 48;

    /// <summary>Questions to choose from; the user can also write their own.</summary>
    public static readonly string[] Suggested =
    {
        "What was the name of your first school?",
        "In which town or village was your mother born?",
        "What was the name of your first pet?",
        "What was the first film you saw in a cinema?",
        "What is the name of the street you grew up on?",
        "What was your childhood nickname?",
        "What was the make of your first bike or car?",
        "What is your oldest cousin's first name?",
        "What was the name of your favourite teacher?",
        "Where did you go on your first trip away from home?",
    };

    /// <summary>Answers are compared without case, accents' composition, extra spaces or surrounding punctuation.</summary>
    public static string Normalize(string? answer)
    {
        var s = (answer ?? "").Normalize(NormalizationForm.FormKC).Trim().ToLowerInvariant();
        s = Regex.Replace(s, @"\s+", " ");
        return s.Trim('.', ',', '!', '?', '"', '\'', ' ');
    }

    /// <summary>Why these questions and answers can't be used, or null.</summary>
    public static string? Problem(IReadOnlyList<string> questions, IReadOnlyList<string> answers, int needed)
    {
        if (questions.Count < 1 || questions.Count > 5) return "Choose 1 to 5 questions.";
        if (answers.Count != questions.Count) return "Answer every question.";
        for (var i = 0; i < questions.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(questions[i])) return $"Question {i + 1} is empty.";
            if (Normalize(answers[i]).Length < 2) return $"The answer to \"{questions[i]}\" is too short.";
        }
        if (questions.Select(q => q.Trim().ToLowerInvariant()).Distinct().Count() != questions.Count) return "Use different questions.";
        if (answers.Select(Normalize).Distinct().Count() != answers.Count) return "Give a different answer to each question.";
        if (needed < 1 || needed > questions.Count) return $"Answers needed must be 1 to {questions.Count}.";
        return null;
    }

    static IEnumerable<List<int>> Subsets(int n, int k)
    {
        static IEnumerable<List<int>> Go(int start, int n, int k, List<int> cur)
        {
            if (cur.Count == k) { yield return new List<int>(cur); yield break; }
            for (var i = start; i < n; i++) { cur.Add(i); foreach (var s in Go(i + 1, n, k, cur)) yield return s; cur.RemoveAt(cur.Count - 1); }
        }
        return Go(0, n, k, new List<int>());
    }

    static byte[] Key(IEnumerable<string> answers, IEnumerable<int> idx, byte[] salt, int iterations)
    {
        var text = string.Join("\u001f", answers.Select(Normalize));
        var s = salt.Concat(Encoding.UTF8.GetBytes("|" + string.Join(",", idx))).ToArray();
        return Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(text), s, iterations, HashAlgorithmName.SHA256, 32);
    }

    static byte[] Aad(IEnumerable<int> idx) => Encoding.UTF8.GetBytes("ledge-questions/v1/" + string.Join(",", idx));

    /// <summary>Seals <paramref name="secret"/> so that the right answers to <paramref name="needed"/> questions open it.</summary>
    public static QuestionLock Create(IReadOnlyList<string> questions, IReadOnlyList<string> answers, int needed, int delayHours, byte[] secret, int iterations = Iterations)
    {
        if (Problem(questions, answers, needed) is { } p) throw new ArgumentException(p);
        var salt = RandomNumberGenerator.GetBytes(16);
        var l = new QuestionLock
        {
            Questions = questions.Select(q => q.Trim()).ToList(), Needed = needed,
            DelayHours = Math.Clamp(delayHours, MinDelayHours, MaxDelayHours),
            Salt = Convert.ToBase64String(salt), Iterations = iterations,
        };
        foreach (var idx in Subsets(questions.Count, needed))
        {
            var k = Key(idx.Select(i => answers[i]), idx, salt, iterations);
            try { l.Wraps.Add(new QuestionWrap { Indexes = idx, Sealed = Convert.ToBase64String(Seal(k, secret, Aad(idx))) }); }
            finally { CryptographicOperations.ZeroMemory(k); }
        }
        return l;
    }

    /// <summary>Tries the given answers (null or empty = not answered). Returns the secret, or null when they're wrong.</summary>
    public static byte[]? Open(QuestionLock l, IReadOnlyList<string?> answers)
    {
        if (answers.Count != l.Questions.Count) return null;
        var salt = Convert.FromBase64String(l.Salt);
        var given = Enumerable.Range(0, answers.Count).Where(i => Normalize(answers[i]).Length > 0).ToHashSet();
        foreach (var w in l.Wraps.Where(w => w.Indexes.All(given.Contains)))
        {
            var k = Key(w.Indexes.Select(i => answers[i]!), w.Indexes, salt, l.Iterations);
            try { return Unseal(k, Convert.FromBase64String(w.Sealed), Aad(w.Indexes)); }
            catch (CryptographicException) { }
            finally { CryptographicOperations.ZeroMemory(k); }
        }
        return null;
    }

    static byte[] Seal(byte[] key, byte[] plain, byte[] aad)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var c = new byte[plain.Length]; var tag = new byte[16];
        using var g = new AesGcm(key, 16);
        g.Encrypt(nonce, plain, c, tag, aad);
        return nonce.Concat(c).Concat(tag).ToArray();
    }

    static byte[] Unseal(byte[] key, byte[] data, byte[] aad)
    {
        if (data.Length < 28) throw new CryptographicException("too short");
        var nonce = data[..12]; var tag = data[^16..]; var c = data[12..^16];
        var p = new byte[c.Length];
        using var g = new AesGcm(key, 16);
        g.Decrypt(nonce, c, tag, p, aad);
        return p;
    }
}

/// <summary>
/// The waiting period for opening with security questions: the first right answers start it, and after
/// <see cref="QuestionLock.DelayHours"/> the questions must be answered right again. Kept by the app (a policy, not
/// encryption: see the docs).
/// </summary>
public sealed class QuestionRequest
{
    public DateTime StartedUtc { get; set; }
    public int DelayHours { get; set; }
    public DateTime ReadyUtc => StartedUtc.AddHours(DelayHours);
    public bool IsReady(DateTime nowUtc) => nowUtc >= ReadyUtc;
    /// <summary>A request is dropped 7 days after it became ready, so an old one can't be used much later.</summary>
    public bool IsExpired(DateTime nowUtc) => nowUtc > ReadyUtc.AddDays(7);
}
