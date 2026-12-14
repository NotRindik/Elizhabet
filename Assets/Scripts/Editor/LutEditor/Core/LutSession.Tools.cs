using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace LutEditor
{
    public sealed partial class LutSession
    {
        public Vector2Int? FocusPixel { get; private set; }
        public int ProblemTotal => Frames.Sum(f => f.Problems.Count);

        public Color32? ReplaceFrom { get; private set; }
        public Color32? ReplaceTo { get; private set; }

        public bool FromClip { get; private set; }

        private int _problemFrame = -1;
        private int _problemIndex = -1;

        public void ClearFocus()
        {
            if (!FocusPixel.HasValue)
                return;
            FocusPixel = null;
            Raise(LutChange.Focus);
        }

        public bool NextProblem(bool back, out int number, out int total)
        {
            number = 0;
            total = ProblemTotal;
            if (total == 0 || Frames.Count == 0)
                return false;
            int frame = Selected < 0 ? 0 : Selected;
            int index = _problemFrame == frame ? _problemIndex : (back ? int.MaxValue : -1);
            for (int step = 0; step <= Frames.Count; step++)
            {
                var problems = Frames[frame].Problems;
                int next = back ? Mathf.Min(index, problems.Count) - 1 : index + 1;
                if (next >= 0 && next < problems.Count)
                {
                    _problemFrame = frame;
                    _problemIndex = next;
                    if (frame != Selected)
                        Select(frame);
                    FocusPixel = problems[next].pixel;
                    number = Frames.Take(frame).Sum(f => f.Problems.Count) + next + 1;
                    Raise(LutChange.Focus);
                    return true;
                }
                frame = (frame + (back ? -1 : 1) + Frames.Count) % Frames.Count;
                index = back ? int.MaxValue : -1;
            }
            return false;
        }

        public void SetReplaceFrom(Color32? c)
        {
            ReplaceFrom = c;
            Raise(LutChange.Tool);
        }

        public void SetReplaceTo(Color32? c)
        {
            ReplaceTo = c;
            Raise(LutChange.Tool);
        }

        public int CountColor(Color32 c, bool all, out int frames)
        {
            frames = 0;
            int n = 0;
            foreach (var f in all ? Frames : Current != null ? new[] { Current }.ToList() : new System.Collections.Generic.List<LutFrame>())
            {
                if (f.Weights == null)
                    continue;
                int k = f.Weights.Pixels.Count(p => p.Equals(c));
                if (k == 0)
                    continue;
                n += k;
                frames++;
            }
            return n;
        }

        public int ReplaceColor(bool all, out int frames)
        {
            frames = 0;
            if (!ReplaceFrom.HasValue || !ReplaceTo.HasValue || ReplaceFrom.Value.Equals(ReplaceTo.Value))
                return 0;
            CommitPaste();
            var a = ReplaceFrom.Value;
            var b = ReplaceTo.Value;
            var e = NewEntry();
            int total = 0;
            var scope = all ? Frames.ToList() : Current != null ? new[] { Current }.ToList() : new System.Collections.Generic.List<LutFrame>();
            foreach (var f in scope)
            {
                if (f.Weights == null)
                    continue;
                bool onlySelection = !all && SelectionMatches(f);
                var snapshot = (Color32[])f.Weights.Pixels.Clone();
                int n = 0;
                for (int i = 0; i < f.Weights.Pixels.Length; i++)
                {
                    if (!f.Weights.Pixels[i].Equals(a) || (onlySelection && !SelMask[i]))
                        continue;
                    f.Weights.Pixels[i] = b;
                    n++;
                }
                if (n == 0)
                    continue;
                e.Items.Add(new HistoryItem { Frame = f, Pixels = snapshot });
                f.Dirty = true;
                RebuildFrame(f);
                total += n;
                frames++;
            }
            if (total == 0)
                return 0;
            PushEntry(e);
            RebuildUnused();
            if (SelMask != null)
                RebuildEdges();
            Raise(LutChange.Pixels);
            return total;
        }

        public bool SwapFrame(int direction)
        {
            CommitPaste();
            int i = Selected;
            int j = i + direction;
            if (i < 0 || j < 0 || j >= Frames.Count)
                return false;
            var a = Frames[i];
            var b = Frames[j];
            if (a.Weights == null || b.Weights == null || a.Weights.Width != b.Weights.Width || a.Weights.Height != b.Weights.Height)
                return false;
            var e = NewEntry();
            Snap(e, a);
            Snap(e, b);
            PushEntry(e);
            var tmp = (Color32[])a.Weights.Pixels.Clone();
            System.Array.Copy(b.Weights.Pixels, a.Weights.Pixels, tmp.Length);
            System.Array.Copy(tmp, b.Weights.Pixels, tmp.Length);
            a.Dirty = true;
            b.Dirty = true;
            RebuildFrame(a);
            RebuildFrame(b);
            Selected = j;
            if (SelMask != null)
                RebuildEdges();
            Raise(LutChange.Pixels | LutChange.Selection);
            return true;
        }

        public bool DuplicateFrame(out string message)
        {
            CommitPaste();
            var f = Current;
            if (f?.Weights == null || !f.FullImage || string.IsNullOrEmpty(f.Path))
            {
                message = "Дублировать можно только кадр-файл с weights";
                return false;
            }
            var dir = Path.GetDirectoryName(f.Path)?.Replace('\\', '/') ?? "";
            var name = Path.GetFileNameWithoutExtension(f.Path);
            var m = Regex.Match(name, @"^(.*?)(\d+)$");
            string prefix = m.Success ? m.Groups[1].Value : name + "_";
            int next = 2;
            foreach (var file in Directory.GetFiles(dir, prefix + "*.png"))
            {
                var n = Path.GetFileNameWithoutExtension(file);
                var mm = Regex.Match(n, "^" + Regex.Escape(prefix) + @"(\d+)$");
                if (mm.Success && int.TryParse(mm.Groups[1].Value, out int k))
                    next = Mathf.Max(next, k + 1);
            }
            var path = $"{dir}/{prefix}{next}.png";
            if (!AssetDatabase.CopyAsset(f.Path, path))
            {
                message = "Не получилось скопировать " + f.Path;
                return false;
            }
            var sprite = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().FirstOrDefault();
            var uv = sprite != null ? LutImage.LoadSprite(sprite, out _, out bool full) : null;
            if (uv == null)
            {
                message = "Копия создана, но спрайт не загрузился: " + path;
                return false;
            }
            var copy = new LutFrame(sprite, path, uv, true)
            {
                Weights = f.Weights.Clone(),
                Dirty = true
            };
            Frames.Add(copy);
            if (!FromClip)
                Sequence.Add((Frames.Count - 1, 1f / Fps));
            RebuildFrame(copy);
            RebuildUnused();
            Selected = Frames.Count - 1;
            Raise(LutChange.Frames | LutChange.Selection | LutChange.Pixels);
            message = $"Создан {Path.GetFileName(path)}. Weights запишется по Ctrl+S";
            return true;
        }
    }
}
