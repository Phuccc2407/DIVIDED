using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

[Serializable]
public sealed class RollCallQuestionBank
{
    public RollCallQuestion[] questions;
}

[Serializable]
public sealed class RollCallQuestion
{
    public string id, topic, prompt;
    public int difficulty;
    public string[] answers;

    public int Match(string input)
    {
        if (topic == "Toán học")
            return Array.IndexOf(answers, input.Trim());
        string key = Normalize(input);
        if (key.Length == 0) return -1;
        int near = -1;
        bool ambiguous = false;
        for (int i = 0; i < answers.Length; i++)
        {
            foreach (string spelling in answers[i].Split('|'))
            {
                string candidate = Normalize(spelling);
                if (candidate == key) return i;
                if (key.Length < 5 || !OneEdit(key, candidate)) continue;
                if (near >= 0 && near != i) ambiguous = true;
                near = i;
            }
        }
        return ambiguous ? -2 : near;
    }

    public string Display(int index) => answers[index].Split('|')[0];

    public static int EliminatedSeats(int[] answers, int excluded)
    {
        int eliminated = 0;
        for (int i = 0; i < answers.Length; i++)
        {
            if ((excluded & (1 << i)) != 0) continue;
            if (answers[i] < 0) eliminated |= 1 << i;
            else for (int j = i + 1; j < answers.Length; j++)
                if ((excluded & (1 << j)) == 0 && answers[i] == answers[j])
                    eliminated |= (1 << i) | (1 << j);
        }
        return eliminated;
    }

    private static string Normalize(string text)
    {
        var normalized = new StringBuilder();
        foreach (char c in text.ToLowerInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsLetterOrDigit(c)) normalized.Append(c == 'đ' ? 'd' : c);
        }
        return normalized.ToString();
    }

    private static bool OneEdit(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 1) return false;
        if (a.Length > b.Length) return OneEdit(b, a);
        int i = 0;
        while (i < a.Length && a[i] == b[i]) i++;
        if (i == a.Length) return b.Length > a.Length;
        return a.Substring(a.Length == b.Length ? i + 1 : i) == b.Substring(i + 1)
            || (a.Length == b.Length && i + 1 < a.Length && a[i] == b[i + 1]
                && a[i + 1] == b[i] && a.Substring(i + 2) == b.Substring(i + 2));
    }
}
