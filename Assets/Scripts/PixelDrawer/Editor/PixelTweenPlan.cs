#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;
using Image = PixelTweenSolver.Image;
using Motion = PixelTweenSolver.Motion;

public class PixelTweenPlan
{
    const int MaxObjects = 80;
    const int MaxCandidates = 4;

    class Part
    {
        public Image a;
        public Image b;
        public Motion motion;
    }

    class Guess
    {
        public bool[] stillA;
        public bool[] stillB;
        public bool[] lostA;
        public bool[] lostB;
        public readonly List<Part> parts = new List<Part>();
        public double errors;
    }

    readonly Image a;
    readonly Image b;
    readonly PixelTween tween;
    readonly PixelTween plain;
    Guess best;

    public PixelTweenPlan(Image a, Image b, PixelTween tween)
    {
        this.a = a;
        this.b = b;
        this.tween = tween.Clone();
        plain = new PixelTween { path = tween.path };
        Build();
    }

    public double MainAngle
    {
        get
        {
            var main = Main();
            return main != null ? main.motion.angle : 0;
        }
    }

    public int PartCount
    {
        get { return best.parts.Count; }
    }

    public PixelData Render(double s, int maxSize)
    {
        var pieces = new List<PixelData>();
        Add(pieces, a, best.stillA);
        Add(pieces, b, best.stillB);
        if(s < 0.5) Add(pieces, a, best.lostA);
        else Add(pieces, b, best.lostB);
        for(var i = 0; i < best.parts.Count; i++)
        {
            var part = best.parts[i];
            pieces.Add(PixelTweenSolver.Render(part.a, part.b, part.motion, s, maxSize));
        }
        return Merge(pieces, maxSize);
    }

    void Build()
    {
        var maskA = Opaque(a);
        var maskB = Opaque(b);
        var stillA = new bool[a.ids.Length];
        TakeStill(maskA, maskB, stillA);

        var restA = Sub(a, maskA);
        var restB = Sub(b, maskB);
        if(restA == null || restB == null)
        {
            best = new Guess { stillA = stillA, stillB = new bool[b.ids.Length], lostA = maskA, lostB = maskB };
            return;
        }

        var single = new Guess { stillA = stillA, stillB = new bool[b.ids.Length], lostA = new bool[a.ids.Length], lostB = new bool[b.ids.Length] };
        var whole = new Part { a = restA, b = restB, motion = PixelTweenSolver.Solve(restA, restB, tween) };
        single.parts.Add(whole);
        single.errors = Errors(whole);
        best = single;
        if(single.errors > 3)
        {
            var grouped = Clone(single, maskA, maskB);
            Group(grouped);
            Take(grouped);
            if(best.errors > 3)
            {
                var layered = Clone(single, maskA, maskB);
                if(PeelBackground(layered))
                {
                    Group(layered);
                    Take(layered);
                }
            }
        }

        if(best == single) return;
        var main = Main();
        if(main != null && (tween.overrideAngle || tween.overridePivot || tween.hasHint)) main.motion = PixelTweenSolver.Solve(main.a, main.b, tween);
    }

    void Take(Guess guess)
    {
        if(guess.errors < best.errors * 0.6 - 2) best = guess;
    }

    static Guess Clone(Guess source, bool[] maskA, bool[] maskB)
    {
        return new Guess
        {
            stillA = (bool[])source.stillA.Clone(),
            stillB = (bool[])source.stillB.Clone(),
            lostA = (bool[])maskA.Clone(),
            lostB = (bool[])maskB.Clone()
        };
    }

    Part Main()
    {
        Part main = null;
        for(var i = 0; i < best.parts.Count; i++)
        {
            var part = best.parts[i];
            if(IsStill(part.motion)) continue;
            if(main == null || Count(part.a) > Count(main.a)) main = part;
        }
        return main;
    }

    static bool IsStill(Motion motion)
    {
        return motion.angle == 0 && Math.Abs(motion.shiftX) < 0.5 && Math.Abs(motion.shiftY) < 0.5;
    }

    void TakeStill(bool[] maskA, bool[] maskB, bool[] still)
    {
        var partsA = Components(a, maskA);
        var labels = new int[b.ids.Length];
        var sizes = new List<int> { 0 };
        var partsB = Components(b, maskB);
        for(var i = 0; i < partsB.Count; i++)
        {
            sizes.Add(partsB[i].Count);
            for(var k = 0; k < partsB[i].Count; k++) labels[partsB[i][k]] = i + 1;
        }
        for(var i = 0; i < partsA.Count; i++)
        {
            var part = partsA[i];
            var label = 0;
            var same = true;
            for(var k = 0; k < part.Count && same; k++)
            {
                var other = Across(a, b, part[k]);
                same = other >= 0 && labels[other] != 0 && SameColor(part[k], other) && (label == 0 || labels[other] == label);
                if(same) label = labels[other];
            }
            if(!same || sizes[label] != part.Count) continue;
            for(var k = 0; k < part.Count; k++)
            {
                maskA[part[k]] = false;
                maskB[Across(a, b, part[k])] = false;
                still[part[k]] = true;
            }
        }
    }

    void Group(Guess guess)
    {
        var restA = Objects(a, guess.lostA);
        var restB = Objects(b, guess.lostB);
        while(restA.Count > 0 && restB.Count > 0)
        {
            var first = restA[0];
            restA.RemoveAt(0);
            var imageA = Sub(a, first);
            var candidates = Candidates(imageA, restB);
            Part found = null;
            List<int> foundB = null;
            var bestScore = double.MaxValue;
            for(var i = 0; i < candidates.Count; i++)
            {
                var part = new Part { a = imageA, b = Sub(b, candidates[i]) };
                part.motion = PixelTweenSolver.Solve(part.a, part.b, plain);
                var miss = Miss(part);
                if(miss > 0.35) continue;
                var score = miss * 3 + (part.a.Center - part.b.Center).magnitude * 0.004;
                if(score >= bestScore) continue;
                bestScore = score;
                found = part;
                foundB = candidates[i];
            }
            if(found == null) continue;
            restB.Remove(foundB);

            var joinedA = new List<int>(first);
            var joinedB = new List<int>(foundB);
            Join(found.motion, false, a, restA, joinedA, b, restB);
            if(joinedA.Count > first.Count) Join(found.motion, true, b, restB, joinedB, a, new List<List<int>> { joinedA });
            if(joinedA.Count > first.Count && joinedB.Count > foundB.Count)
            {
                var union = new Part { a = Sub(a, joinedA), b = Sub(b, joinedB) };
                union.motion = PixelTweenSolver.Solve(union.a, union.b, plain);
                found = union;
            }
            else
            {
                if(joinedA.Count > first.Count) PutBack(a, restA, joinedA, first);
                if(joinedB.Count > foundB.Count) PutBack(b, restB, joinedB, foundB);
                joinedA = first;
                joinedB = foundB;
            }
            guess.parts.Add(found);
            guess.errors += Errors(found);
            for(var i = 0; i < joinedA.Count; i++) guess.lostA[joinedA[i]] = false;
            for(var i = 0; i < joinedB.Count; i++) guess.lostB[joinedB[i]] = false;
        }
        guess.errors += Count(guess.lostA) + Count(guess.lostB);
    }

    static void PutBack(Image image, List<List<int>> rest, List<int> joined, List<int> original)
    {
        var mask = new bool[image.ids.Length];
        for(var i = 0; i < joined.Count; i++) mask[joined[i]] = true;
        for(var i = 0; i < original.Count; i++) mask[original[i]] = false;
        rest.AddRange(Components(image, mask));
        rest.Sort((l, r) => r.Count.CompareTo(l.Count));
    }

    static void Join(Motion motion, bool inverse, Image from, List<List<int>> pending, List<int> joined, Image to, List<List<int>> targets)
    {
        var mask = new bool[to.ids.Length];
        for(var i = 0; i < targets.Count; i++)
            for(var k = 0; k < targets[i].Count; k++) mask[targets[i][k]] = true;
        for(var i = pending.Count - 1; i >= 0; i--)
        {
            var part = pending[i];
            var bad = 0;
            for(var k = 0; k < part.Count; k++)
                if(!Hits(from, part[k], motion, inverse, to, mask)) bad++;
            if(bad > part.Count * 0.15) continue;
            joined.AddRange(part);
            pending.RemoveAt(i);
        }
    }

    List<List<int>> Candidates(Image image, List<List<int>> rest)
    {
        var size = Count(image);
        var center = image.Center;
        var histogram = Histogram(image);
        var scored = new List<KeyValuePair<double, List<int>>>();
        for(var i = 0; i < rest.Count; i++)
        {
            var ratio = Math.Min(size, rest[i].Count) / (double)Math.Max(size, rest[i].Count);
            if(ratio < 0.5) continue;
            var other = Sub(b, rest[i]);
            var common = 0.0;
            foreach(var pair in Histogram(other))
            {
                double value;
                if(histogram.TryGetValue(pair.Key, out value)) common += Math.Min(value, pair.Value);
            }
            if(common < 0.4) continue;
            scored.Add(new KeyValuePair<double, List<int>>(2 - ratio - common + (other.Center - center).magnitude * 0.002, rest[i]));
        }
        scored.Sort((l, r) => l.Key.CompareTo(r.Key));
        var result = new List<List<int>>();
        for(var i = 0; i < scored.Count && i < MaxCandidates; i++) result.Add(scored[i].Value);
        return result;
    }

    bool PeelBackground(Guess guess)
    {
        var shared = 0;
        var clash = new bool[a.ids.Length];
        for(var i = 0; i < guess.lostA.Length; i++)
        {
            if(!guess.lostA[i]) continue;
            var other = Across(a, b, i);
            if(other < 0 || !guess.lostB[other]) continue;
            if(SameColor(i, other)) shared++;
            else clash[i] = true;
        }
        if(shared < 0.3 * Math.Min(Count(guess.lostA), Count(guess.lostB))) return false;

        var ground = new bool[a.ids.Length];
        for(var i = 0; i < guess.lostA.Length; i++)
        {
            if(!guess.lostA[i] || clash[i]) continue;
            var other = Across(a, b, i);
            if(other < 0 || !guess.lostB[other]) continue;
            ground[i] = true;
        }

        var sides = Sides(clash, ground);
        for(var i = 0; i < clash.Length; i++)
        {
            if(!clash[i] || sides[i] == 0) continue;
            var other = Across(a, b, i);
            if(sides[i] > 0)
            {
                guess.stillA[i] = true;
                guess.lostA[i] = false;
            }
            else
            {
                guess.stillB[other] = true;
                guess.lostB[other] = false;
            }
        }
        for(var i = 0; i < ground.Length; i++)
        {
            if(!ground[i]) continue;
            guess.stillA[i] = true;
            guess.lostA[i] = false;
            guess.lostB[Across(a, b, i)] = false;
        }
        return true;
    }

    int[] Sides(bool[] clash, bool[] ground)
    {
        var counts = new Dictionary<int, int>();
        var total = 0;
        for(var i = 0; i < ground.Length; i++)
        {
            if(!ground[i]) continue;
            int n;
            counts.TryGetValue(a.ids[i], out n);
            counts[a.ids[i]] = n + 1;
            total++;
        }
        var palette = new List<Color32>();
        foreach(var pair in counts)
            if(pair.Value >= Math.Max(2, total * 0.001)) palette.Add(a.colors[pair.Key]);

        var knownA = new Dictionary<int, bool>();
        var knownB = new Dictionary<int, bool>();
        var sides = new int[clash.Length];
        var queue = new Queue<int>();
        for(var i = 0; i < clash.Length; i++)
        {
            if(!clash[i]) continue;
            var likeA = InPalette(a, a.ids[i], palette, knownA);
            var likeB = InPalette(b, b.ids[Across(a, b, i)], palette, knownB);
            if(likeA == likeB) continue;
            sides[i] = likeA ? 1 : -1;
            queue.Enqueue(i);
        }
        while(queue.Count > 0)
        {
            var index = queue.Dequeue();
            for(var side = 0; side < 4; side++)
            {
                var near = Step(a, index, side);
                if(near < 0 || !clash[near] || sides[near] != 0) continue;
                sides[near] = sides[index];
                queue.Enqueue(near);
            }
        }
        return sides;
    }

    static bool InPalette(Image image, int id, List<Color32> palette, Dictionary<int, bool> known)
    {
        bool result;
        if(known.TryGetValue(id, out result)) return result;
        for(var i = 0; i < palette.Count && !result; i++) result = Difference(image.colors[id], palette[i]) < 0.02;
        known[id] = result;
        return result;
    }

    static double Errors(Part part)
    {
        return Miss(part) * (Count(part.a) + Count(part.b));
    }

    static double Miss(Part part)
    {
        var bad = 0;
        var total = 0;
        for(var i = 0; i < part.a.ids.Length; i++)
        {
            if(part.a.ids[i] == 0) continue;
            total++;
            if(!Hits(part.a, i, part.motion, false, part.b, null)) bad++;
        }
        for(var i = 0; i < part.b.ids.Length; i++)
        {
            if(part.b.ids[i] == 0) continue;
            total++;
            if(!Hits(part.b, i, part.motion, true, part.a, null)) bad++;
        }
        return bad / (double)Math.Max(1, total);
    }

    static bool Hits(Image from, int index, Motion motion, bool inverse, Image to, bool[] mask)
    {
        double x = from.origin.x + index % from.width + 0.5;
        double y = from.origin.y + index / from.width + 0.5;
        if(inverse) motion.Inverse(1, x, y, out x, out y);
        else motion.Forward(1, x, y, out x, out y);
        var cx = (int)Math.Floor(x) - to.origin.x;
        var cy = (int)Math.Floor(y) - to.origin.y;
        var color = from.colors[from.ids[index]];
        for(var oy = -1; oy <= 1; oy++)
        {
            for(var ox = -1; ox <= 1; ox++)
            {
                var px = cx + ox;
                var py = cy + oy;
                if(px < 0 || py < 0 || px >= to.width || py >= to.height) continue;
                var i = py * to.width + px;
                if(to.ids[i] == 0 || (mask != null && !mask[i])) continue;
                if(Difference(color, to.colors[to.ids[i]]) < 0.12) return true;
            }
        }
        return false;
    }

    static double Difference(Color32 l, Color32 r)
    {
        return (Math.Abs(l.r - r.r) + Math.Abs(l.g - r.g) + Math.Abs(l.b - r.b)) / 765.0;
    }

    bool SameColor(int indexA, int indexB)
    {
        var ia = a.ids[indexA];
        var ib = b.ids[indexB];
        var l = a.colors[ia];
        var r = b.colors[ib];
        return l.r == r.r && l.g == r.g && l.b == r.b && l.a == r.a && a.glows[ia] == b.glows[ib];
    }

    static int Across(Image from, Image to, int index)
    {
        var x = index % from.width + from.origin.x - to.origin.x;
        var y = index / from.width + from.origin.y - to.origin.y;
        return x < 0 || y < 0 || x >= to.width || y >= to.height ? -1 : y * to.width + x;
    }

    static int Step(Image image, int index, int side)
    {
        var x = index % image.width + (side == 0 ? 1 : side == 1 ? -1 : 0);
        var y = index / image.width + (side == 2 ? 1 : side == 3 ? -1 : 0);
        return x < 0 || y < 0 || x >= image.width || y >= image.height ? -1 : y * image.width + x;
    }

    static bool[] Opaque(Image image)
    {
        var mask = new bool[image.ids.Length];
        for(var i = 0; i < mask.Length; i++) mask[i] = image.ids[i] != 0;
        return mask;
    }

    static int Count(bool[] mask)
    {
        var n = 0;
        for(var i = 0; i < mask.Length; i++)
            if(mask[i]) n++;
        return n;
    }

    static int Count(Image image)
    {
        var n = 0;
        for(var i = 0; i < image.ids.Length; i++)
            if(image.ids[i] != 0) n++;
        return n;
    }

    static Dictionary<int, double> Histogram(Image image)
    {
        var result = new Dictionary<int, double>();
        var share = 1.0 / Count(image);
        for(var i = 0; i < image.ids.Length; i++)
        {
            if(image.ids[i] == 0) continue;
            var c = image.colors[image.ids[i]];
            var key = c.r >> 4 | c.g >> 4 << 4 | c.b >> 4 << 8;
            double old;
            result.TryGetValue(key, out old);
            result[key] = old + share;
        }
        return result;
    }

    static List<List<int>> Objects(Image image, bool[] mask)
    {
        var parts = Components(image, mask);
        parts.Sort((l, r) => r.Count.CompareTo(l.Count));
        if(parts.Count > MaxObjects) parts.RemoveRange(MaxObjects, parts.Count - MaxObjects);
        return parts;
    }

    static List<List<int>> Components(Image image, bool[] mask)
    {
        var result = new List<List<int>>();
        var seen = new bool[mask.Length];
        var stack = new Stack<int>();
        for(var i = 0; i < mask.Length; i++)
        {
            if(!mask[i] || seen[i]) continue;
            var part = new List<int>();
            seen[i] = true;
            stack.Push(i);
            while(stack.Count > 0)
            {
                var index = stack.Pop();
                part.Add(index);
                var x = index % image.width;
                var y = index / image.width;
                for(var ny = Math.Max(0, y - 1); ny <= Math.Min(image.height - 1, y + 1); ny++)
                {
                    for(var nx = Math.Max(0, x - 1); nx <= Math.Min(image.width - 1, x + 1); nx++)
                    {
                        var next = ny * image.width + nx;
                        if(!mask[next] || seen[next]) continue;
                        seen[next] = true;
                        stack.Push(next);
                    }
                }
            }
            result.Add(part);
        }
        return result;
    }

    static Image Sub(Image image, bool[] mask)
    {
        var pixels = new List<int>();
        for(var i = 0; i < mask.Length; i++)
            if(mask[i]) pixels.Add(i);
        return Sub(image, pixels);
    }

    static Image Sub(Image image, List<int> pixels)
    {
        if(pixels.Count == 0) return null;
        int minX = image.width, minY = image.height, maxX = -1, maxY = -1;
        for(var i = 0; i < pixels.Count; i++)
        {
            var x = pixels[i] % image.width;
            var y = pixels[i] / image.width;
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }
        var result = new Image(image.colors, image.glows)
        {
            width = maxX - minX + 1,
            height = maxY - minY + 1,
            origin = image.origin + new Vector2Int(minX, minY)
        };
        result.ids = new int[result.width * result.height];
        for(var i = 0; i < pixels.Count; i++)
            result.ids[(pixels[i] / image.width - minY) * result.width + pixels[i] % image.width - minX] = image.ids[pixels[i]];
        return result;
    }

    static void Add(List<PixelData> pieces, Image image, bool[] mask)
    {
        var part = Sub(image, mask);
        if(part == null) return;
        var data = new PixelData { width = part.width, height = part.height, origin = part.origin, pixels = new Color32[part.ids.Length], emission = new byte[part.ids.Length] };
        for(var i = 0; i < part.ids.Length; i++)
        {
            data.pixels[i] = part.colors[part.ids[i]];
            data.emission[i] = part.glows[part.ids[i]];
        }
        pieces.Add(data);
    }

    static PixelData Merge(List<PixelData> pieces, int maxSize)
    {
        pieces.RemoveAll(p => p.width == 0 || p.height == 0);
        if(pieces.Count == 0) return default(PixelData);
        if(pieces.Count == 1) return pieces[0];
        var min = pieces[0].origin;
        var max = min;
        for(var i = 0; i < pieces.Count; i++)
        {
            min = Vector2Int.Min(min, pieces[i].origin);
            max = Vector2Int.Max(max, pieces[i].origin + new Vector2Int(pieces[i].width, pieces[i].height));
        }
        var result = new PixelData { origin = min, width = Mathf.Min(maxSize, max.x - min.x), height = Mathf.Min(maxSize, max.y - min.y) };
        result.pixels = new Color32[result.width * result.height];
        result.emission = new byte[result.pixels.Length];
        for(var i = 0; i < pieces.Count; i++)
        {
            var piece = pieces[i];
            for(var y = 0; y < piece.height; y++)
            {
                var ty = y + piece.origin.y - min.y;
                if(ty >= result.height) break;
                for(var x = 0; x < piece.width; x++)
                {
                    var from = y * piece.width + x;
                    if(piece.pixels[from].a == 0) continue;
                    var tx = x + piece.origin.x - min.x;
                    if(tx >= result.width) break;
                    var to = ty * result.width + tx;
                    result.pixels[to] = piece.pixels[from];
                    result.emission[to] = piece.emission[from];
                }
            }
        }
        return result;
    }
}
#endif
