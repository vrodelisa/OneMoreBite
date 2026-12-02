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
            { "test_gifts",   new[] { "Тест подарков", "Test gifts" } },
            { "test_exit",    new[] { "Выйти из теста", "Leave test" } },
            { "test_badge",   new[] { "ТЕСТ: сохранение и рейтинги не меняются", "TEST: save and leaderboards untouched" } },
            { "test_title",   new[] { "Тест подарков (без эфира)", "Gift test (no stream)" } },
            { "test_as_streamer", new[] { "От имени Лизы (ручная команда)", "As Lisa (manual command)" } },
            { "test_gifts_header", new[] { "Подарки и follow", "Gifts and follow" } },
            { "test_commands_header", new[] { "Команды по ссылкам", "Link commands" } },
            { "test_scenarios_header", new[] { "Проверки из концепции", "Concept checks" } },
            { "test_durations_header", new[] { "Время работы подарков", "Gift durations" } },
            { "plaque_rain",  new[] { "Дождь", "Rain" } },
            { "plaque_reconstruct", new[] { "Ремонт", "Repair" } },
            { "plaque_freeze", new[] { "Заморозка", "Freeze" } },
            { "overlays",     new[] { "Оверлеи для эфира", "Stream overlays" } },
            { "overlay_wins", new[] { "Топ побед", "Top wins" } },
            { "overlay_donors", new[] { "Топ дарителей", "Top gifters" } },
            { "copy",         new[] { "Скопировать", "Copy" } },
            { "copied",       new[] { "Скопировано ✓", "Copied ✓" } },
            { "overlay_hint", new[] { "TikTok LIVE Studio → Добавить источник → Ссылка: вставьте ссылку. Ссылки работают, пока игра открыта.", "TikTok LIVE Studio → Add source → Link: paste the link. Links work while the game is open." } },
            { "server_error", new[] { "Сервер оверлеев не запустился:", "Overlay server failed to start:" } },
            { "new_stream",   new[] { "Новый эфир", "New stream" } },
            { "new_stream_confirm", new[] { "Обнулить топ дарителей? Топ побед и сохранённое дерево не изменятся.", "Reset the top gifters? Wins and the saved tree stay." } },
            { "yes_reset",    new[] { "Да, обнулить", "Yes, reset" } },
            { "no",           new[] { "Нет", "No" } },
            { "empty_top",    new[] { "Пока пусто", "Empty for now" } },
        };

        public static string Get(string key)
        {
            if (T.TryGetValue(key, out var v)) return v[(int)Current];
            return key;
        }

        public static string Get(string key, object a) => string.Format(Get(key), a);
    }
}
