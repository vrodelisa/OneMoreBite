using System;
using System.IO;
using OneMoreBite.Core;
using UnityEngine;

namespace OneMoreBite.Game
{
    /// <summary>Exactly one autosave slot for the unfinished round (JSON in persistentDataPath).</summary>
    [Serializable]
    public class SaveData
    {
        public int version = 1;
        public RoundData round;
        /// <summary>Running effects (with remaining time) and queued viewer actions with their senders.</summary>
        public EngineState engine;
        /// <summary>Ids of already processed events, so a re-delivery after "Продолжить" is still ignored.</summary>
        public EventDeduper dedupe;
        public Vector3 beaverPos;
        public float beaverYaw;
        public float cameraAngle;
        public bool warningPinned;
    }

    public static class SaveSystem
    {
        /// <summary>When true (test/sandbox mode) nothing is written — the real slot stays untouched.</summary>
        public static bool Suspended;

        public static string PathOnDisk => Path.Combine(Application.persistentDataPath, "onemorebite_save.json");

        public static bool HasSave
        {
            get
            {
                var s = Load();
                return s != null && s.round != null && !s.round.fallen;
            }
        }

        public static void Write(SaveData data)
        {
            if (Suspended) return;
            try
            {
                string tmp = PathOnDisk + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(data, true));
                if (File.Exists(PathOnDisk)) File.Delete(PathOnDisk);
                File.Move(tmp, PathOnDisk);
            }
            catch (Exception e) { Debug.LogWarning("[OMB] Save failed: " + e.Message); }
        }

        public static SaveData Load()
        {
            try
            {
                if (!File.Exists(PathOnDisk)) return null;
                return JsonUtility.FromJson<SaveData>(File.ReadAllText(PathOnDisk));
            }
            catch (Exception e) { Debug.LogWarning("[OMB] Load failed: " + e.Message); return null; }
        }

        public static void Clear()
        {
            if (Suspended) return;
            try { if (File.Exists(PathOnDisk)) File.Delete(PathOnDisk); }
            catch (Exception e) { Debug.LogWarning("[OMB] Clear save failed: " + e.Message); }
        }
    }
}
