using System;
using System.IO;
using UnityEngine;

namespace ScrapBreaker
{
    public sealed class SaveManager
    {
        readonly string path;
        bool recovering;
        float deadline = float.PositiveInfinity;

        // A fixed deadline prevents continuous cutting from postponing a save forever.
        public void Request(float now, bool immediate = false)
        {
            deadline = Math.Min(deadline, immediate ? now : now + 3f);
        }

        public bool Due(float now) => now >= deadline;
        public void Retry(float now) => deadline = now + 3f;

        public SaveManager(string directory = null)
        {
            path = Path.Combine(directory ?? Application.persistentDataPath, "phase1.json");
        }

        public SaveDataSchema Load(ScrapPart[] layout)
        {
            foreach (var candidate in new[] {path, path + ".bak"})
            {
                if (!File.Exists(candidate)) continue;
                try
                {
                    var save = JsonUtility.FromJson<SaveDataSchema>(File.ReadAllText(candidate));
                    if (save != null && save.Valid(layout))
                    {
                        recovering = candidate != path;
                        return save;
                    }
                }
                catch (Exception ex) { Debug.LogWarning(ex.Message); }
            }
            if (File.Exists(path) || File.Exists(path + ".bak"))
                throw new InvalidDataException("存档无法验证。文件已保留，请检查 phase1.json 与备份。");
            return null;
        }

        public void Commit(SaveDataSchema data, ScrapPart[] layout)
        {
            if (!data.Valid(layout)) throw new InvalidDataException("存档校验失败");
            string temp = path + ".tmp";
            File.WriteAllText(temp, JsonUtility.ToJson(data));
            if (File.Exists(path)) File.Replace(temp, path, recovering ? null : path + ".bak");
            else File.Move(temp, path);
            recovering = false;
            deadline = float.PositiveInfinity;
        }
    }
}
