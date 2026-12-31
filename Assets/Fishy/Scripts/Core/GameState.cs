using System.Collections.Generic;
using UnityEngine;

namespace Fishy
{
    /// <summary>Run-wide score and the short pop-up messages ("It got away!") the HUD shows.</summary>
    public static class GameState
    {
        public struct Toast
        {
            public string Text;
            public Color Color;
            public float Until;
        }

        public static int Coins => Progression.Coins;
        public static int FishCaught;
        public static int BiggestCatchValue;
        public static string BiggestCatchName = "-";

        static readonly List<Toast> toasts = new List<Toast>();
        public static IReadOnlyList<Toast> Toasts => toasts;

        public static void Reset()
        {
            FishCaught = 0;
            BiggestCatchValue = 0;
            BiggestCatchName = "-";
            toasts.Clear();
        }

        public static void AddCatch(string name, int value)
        {
            FishCaught++;
            if (Progression.Data == null) Progression.Load();
            Progression.Data.totalCaught++;
            Progression.AddCoins(value);
            if (value > BiggestCatchValue)
            {
                BiggestCatchValue = value;
                BiggestCatchName = name;
            }
            Say($"Caught a {name}! +{value} coins", new Color(1f, 0.85f, 0.29f));
        }

        public static void Say(string text) => Say(text, Color.white);

        public static void Say(string text, Color color)
        {
            toasts.Add(new Toast { Text = text, Color = color, Until = Time.time + 2.2f });
            if (toasts.Count > 4) toasts.RemoveAt(0);
        }

        public static void Prune()
        {
            toasts.RemoveAll(t => t.Until < Time.time);
        }
    }
}
