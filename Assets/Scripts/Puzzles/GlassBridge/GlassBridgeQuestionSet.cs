using UnityEngine;

[CreateAssetMenu(menuName = "DIVIDED/Glass Bridge Question Set", fileName = "QuestionSet")]
public sealed class GlassBridgeQuestionSet : ScriptableObject
{
    public string subjectId;
    public string title;
    [TextArea] public string description;
    [Tooltip("Optional reference material used when reviewing the bank.")]
    public string[] referenceUrls;
    public GlassBridgeQuestion[] questions;
    public bool Validate(int minimum, out string error)
    {
        error = "";
        if (string.IsNullOrWhiteSpace(subjectId) || string.IsNullOrWhiteSpace(title)) error = "Missing subject ID or title.";
        else if (questions == null || questions.Length < minimum) error = "Not enough questions.";
        else
        {
            var seen = new System.Collections.Generic.HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var q in questions)
                if (q == null || string.IsNullOrWhiteSpace(q.question) || string.IsNullOrWhiteSpace(q.correctAnswer)
                    || string.IsNullOrWhiteSpace(q.wrongAnswer) || q.correctAnswer.Trim() == q.wrongAnswer.Trim()
                    || !seen.Add(q.question.Trim()))
                { error = "Empty, duplicate or invalid question."; break; }
        }
        return error.Length == 0;
    }
}
