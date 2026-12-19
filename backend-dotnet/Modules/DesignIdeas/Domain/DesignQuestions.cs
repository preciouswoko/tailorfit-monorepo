namespace TailorFit.Modules.DesignIdeas.Domain;

/// <summary>One choice for a follow-up question: what the app shows, what catalogue search looks for, and how a concept image prompt says it.</summary>
public sealed record DesignQuestionOption(string Value, string Label, IReadOnlyList<string> Keywords, string PromptPhrase);

public sealed record DesignQuestion(string Id, string Prompt, IReadOnlyList<DesignQuestionOption> Options);

/// <summary>A garment the customer can ask for. The names match the catalogue's design categories.</summary>
public sealed record GarmentType(string Value, string Label, string PromptPhrase);

/// <summary>A question the customer answered, with the label they saw, kept so tailors read it as asked.</summary>
public sealed record DesignAnswer(string QuestionId, string Question, string Value, string Answer);

/// <summary>
/// What the customer is asked after photographing their fabric (T38): the garment they want, then at most
/// <see cref="MaxQuestions"/> optional follow-up questions. Answers steer catalogue matching and concept image prompts.
/// </summary>
public static class DesignQuestions
{
    public const int MaxQuestions = 5;

    public static readonly IReadOnlyList<GarmentType> Garments =
    [
        new("Agbada", "Agbada", "a flowing Nigerian agbada robe set"),
        new("Kaftan", "Kaftan", "a kaftan"),
        new("Senator", "Senator", "a Nigerian senator-style tunic and trouser set"),
        new("Suit", "Suit", "a tailored suit"),
        new("Shirt", "Shirt", "a shirt"),
        new("Trousers", "Trousers", "a pair of tailored trousers"),
        new("Dress", "Dress", "a dress"),
        new("Gown", "Gown", "an elegant gown"),
        new("SkirtAndBlouse", "Skirt and blouse", "a matching skirt and blouse"),
        new("Bridal", "Bridal", "a bridal outfit"),
        new("Kids", "Kids", "a children's outfit"),
        new("Other", "Something else", "a custom outfit")
    ];

    public static readonly IReadOnlyList<DesignQuestion> All =
    [
        new("occasion", "What's the occasion?",
        [
            new("Wedding", "Wedding", ["wedding", "bridal", "engagement"], "for a wedding"),
            new("Owambe", "Owambe or party", ["owambe", "party", "aso ebi", "asoebi", "celebration"], "for an owambe party"),
            new("Worship", "Church or mosque", ["church", "mosque", "sunday", "jumat"], "for church or mosque"),
            new("Work", "Work", ["office", "work", "corporate", "business"], "for the office"),
            new("Casual", "Everyday", ["casual", "everyday", "simple"], "for everyday wear")
        ]),
        new("fit", "How should it fit?",
        [
            new("Fitted", "Fitted", ["fitted", "slim", "bodycon", "mermaid"], "with a fitted silhouette"),
            new("Regular", "Regular", ["classic", "regular"], "with a classic regular fit"),
            new("Relaxed", "Relaxed or flowing", ["flowing", "loose", "relaxed", "free"], "with a relaxed, flowing silhouette")
        ]),
        new("length", "How long should it be?",
        [
            new("Short", "Above the knee", ["short", "mini"], "above the knee"),
            new("Knee", "Knee length", ["knee"], "knee length"),
            new("Midi", "Midi", ["midi"], "midi length"),
            new("Long", "Ankle or floor", ["long", "maxi", "floor"], "ankle or floor length")
        ]),
        new("sleeve", "What sleeves?",
        [
            new("Sleeveless", "Sleeveless", ["sleeveless", "strapless"], "sleeveless"),
            new("Short", "Short sleeves", ["short sleeve"], "with short sleeves"),
            new("ThreeQuarter", "Three-quarter sleeves", ["3/4", "three quarter"], "with three-quarter sleeves"),
            new("Long", "Long sleeves", ["long sleeve"], "with long sleeves")
        ]),
        new("lining", "Should it be lined?",
        [
            new("Lined", "Lined", ["lined"], "fully lined"),
            new("Unlined", "Unlined", [], "unlined")
        ])
    ];

    /// <summary>The garment with this value (any case), or null.</summary>
    public static GarmentType? FindGarment(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : Garments.FirstOrDefault(g => string.Equals(g.Value, value.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Checks the customer's answers: known questions only, each once, each with one of its options. Unanswered
    /// questions are skipped. Answers come back in question order with the labels the customer saw.
    /// </summary>
    public static (IReadOnlyList<DesignAnswer>? Answers, string? Problem) Validate(IReadOnlyDictionary<string, string?>? answers)
    {
        var result = new List<DesignAnswer>();
        if (answers is null || answers.Count == 0) return (result, null);
        if (answers.Count > MaxQuestions) return (null, $"Answer at most {MaxQuestions} questions.");

        foreach (var key in answers.Keys)
        {
            if (!All.Any(q => string.Equals(q.Id, key, StringComparison.OrdinalIgnoreCase)))
                return (null, $"Unknown question '{key}'. Questions are {string.Join(", ", All.Select(q => q.Id))}.");
        }

        foreach (var question in All)
        {
            var entry = answers.FirstOrDefault(a => string.Equals(a.Key, question.Id, StringComparison.OrdinalIgnoreCase));
            if (entry.Key is null || string.IsNullOrWhiteSpace(entry.Value)) continue;
            var option = question.Options.FirstOrDefault(o => string.Equals(o.Value, entry.Value.Trim(), StringComparison.OrdinalIgnoreCase));
            if (option is null)
                return (null, $"{question.Id} must be one of {string.Join(", ", question.Options.Select(o => o.Value))}.");
            result.Add(new DesignAnswer(question.Id, question.Prompt, option.Value, option.Label));
        }
        return (result, null);
    }

    /// <summary>Words a matching catalogue design is likely to use in its title or description.</summary>
    public static IReadOnlyList<string> KeywordsFor(IEnumerable<DesignAnswer> answers) =>
        answers.SelectMany(a => OptionFor(a)?.Keywords ?? []).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>The answers as short phrases for a concept image prompt, in question order.</summary>
    public static IReadOnlyList<string> PromptPhrasesFor(IEnumerable<DesignAnswer> answers) =>
        answers.Select(a => OptionFor(a)?.PromptPhrase).OfType<string>().ToList();

    private static DesignQuestionOption? OptionFor(DesignAnswer answer) =>
        All.FirstOrDefault(q => q.Id == answer.QuestionId)?.Options.FirstOrDefault(o => o.Value == answer.Value);
}
