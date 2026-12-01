using System.Collections.Generic;
using UnityEngine;

namespace OneMoreBite.Game
{
    public enum Lang { RU = 0, EN = 1 }

    /// <summary>RU/EN strings. Language is a setting independent of the save slot.</summary>
    public static class Loc
    {
        const string PrefKey = "omb_lang";
        public static Lang Current
        {
            get => (Lang)PlayerPrefs.GetInt(PrefKey, 0);
            set { PlayerPrefs.SetInt(PrefKey, (int)value); PlayerPrefs.Save(); }
        }

        static readonly Dictionary<string, string[]> T = new Dictionary<string, string[]>
        {
            { "title",        new[] { "ONE MORE BITE", "ONE MORE BITE" } },
            { "continue",     new[] { "Продолжить", "Continue" } },
            { "play",         new[] { "Играть", "Play" } },
            { "quit",         new[] { "Выход", "Quit" } },
            { "lang",         new[] { "Язык: Русский", "Language: English" } },
            { "choose_tree",  new[] { "Выбери дерево", "Choose a tree" } },
            { "back",         new[] { "Назад", "Back" } },
            { "not_yet",      new[] { "появится позже", "coming later" } },
            { "pause",        new[] { "Пауза", "Paused" } },
            { "resume",       new[] { "Продолжить", "Resume" } },
            { "start_over",   new[] { "Начать сначала", "Start over" } },
            { "main_menu",    new[] { "Главное меню", "Main menu" } },
            { "cracking",     new[] { "ДЕРЕВО ТРЕЩИТ!", "THE TREE IS CRACKING!" } },
            { "cracking_sub", new[] { "Каждый укус может стать последним", "Every bite could be the last" } },
            { "felled_by",    new[] { "Дерево повалил:", "Tree felled by:" } },
            { "beaver",       new[] { "Бобёр", "Beaver" } },
            { "next",         new[] { "Далее", "Continue" } },
            { "total_bites",  new[] { "Всего укусов: {0}", "Total bites: {0}" } },
            { "top5",         new[] { "Топ 5 по укусам", "Top 5 by bites" } },
            { "no_viewers",   new[] { "Зрители пока не помогали", "No viewer help this time" } },
            { "repeat",       new[] { "Повторить это дерево", "Repeat this tree" } },
            { "other_tree",   new[] { "Выбрать другое дерево", "Choose another tree" } },
            { "thaw",         new[] { "До разморозки: {0}", "Bites to thaw: {0}" } },
            { "proto_note",   new[] { "ПРОТОТИП: временные модели и оформление", "PROTOTYPE: temporary models and UI" } },
        };

        public static string Get(string key)
        {
            if (T.TryGetValue(key, out var v)) return v[(int)Current];
            return key;
        }

        public static string Get(string key, object a) => string.Format(Get(key), a);
    }
}
