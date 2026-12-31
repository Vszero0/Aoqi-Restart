using System;
using System.Collections.Generic;

namespace Aoqi.Data
{
    public readonly struct WorldPoint
    {
        public readonly float X;
        public readonly float Y;

        public WorldPoint(float x, float y)
        {
            X = x;
            Y = y;
        }

        public static float Distance(WorldPoint a, WorldPoint b)
        {
            float dx = b.X - a.X;
            float dy = b.Y - a.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        public static float SqrDistance(WorldPoint a, WorldPoint b)
        {
            float dx = b.X - a.X;
            float dy = b.Y - a.Y;
            return dx * dx + dy * dy;
        }
    }

    public readonly struct GridCell : IEquatable<GridCell>
    {
        public readonly int X;
        public readonly int Y;

        public GridCell(int x, int y)
        {
            X = x;
            Y = y;
        }

        public bool Equals(GridCell other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is GridCell other && Equals(other);
        public override int GetHashCode() => (Y << 10) ^ X;
        public static bool operator ==(GridCell a, GridCell b) => a.X == b.X && a.Y == b.Y;
        public static bool operator !=(GridCell a, GridCell b) => !(a == b);
    }

    /// <summary>
    /// Official-grade 120x70 (8px Flash cell) 8-direction A* pathfinder with direct line-of-sight
    /// shortcut (`CanLine`) and greedy string-pulling (`ReducePath`), plus hysteresis-stabilized
    /// 4-direction facing resolver. Zero UnityEngine dependency for headless MonoRunner tests.
    /// </summary>
    public static class WorldGridPathfinder
    {
        public const int GridW = 120;
        public const int GridH = 70;
        public const float StageHalfW = 9.6f;
        public const float StageHalfH = 5.6f;
        public const float MarginX = 0.35f;
        public const float MarginTop = 0.45f;
        public const float MinFootY = -4.60f;

        static readonly int[] DirX = { -1, 1, 0, 0, -1, 1, -1, 1 };
        static readonly int[] DirY = { 0, 0, -1, 1, -1, -1, 1, 1 };
        static readonly float[] DirCost = { 1f, 1f, 1f, 1f, 1.41421356f, 1.41421356f, 1.41421356f, 1.41421356f };

        static float Clamp(float v, float min, float max) => v < min ? min : (v > max ? max : v);
        static int ClampInt(int v, int min, int max) => v < min ? min : (v > max ? max : v);

        public static WorldPoint ClampStage(WorldPoint p)
        {
            return new WorldPoint(
                Clamp(p.X, -StageHalfW + MarginX, StageHalfW - MarginX),
                Clamp(p.Y, MinFootY, StageHalfH - MarginTop));
        }

        public static GridCell WorldToCell(WorldPoint w)
        {
            float u = (w.X + StageHalfW) / (StageHalfW * 2f);
            float v = (w.Y + StageHalfH) / (StageHalfH * 2f);
            int x = ClampInt((int)Math.Floor(u * GridW), 0, GridW - 1);
            int y = ClampInt((int)Math.Floor(v * GridH), 0, GridH - 1);
            return new GridCell(x, y);
        }

        public static WorldPoint CellToWorld(GridCell c)
        {
            float u = (c.X + 0.5f) / GridW;
            float v = (c.Y + 0.5f) / GridH;
            return new WorldPoint(u * StageHalfW * 2f - StageHalfW, v * StageHalfH * 2f - StageHalfH);
        }

        public static bool IsWalkable(bool[,] grid, int x, int y)
        {
            return grid != null && x >= 0 && x < GridW && y >= 0 && y < GridH && grid[x, y];
        }

        public static bool IsWalkable(bool[,] grid, GridCell c) => IsWalkable(grid, c.X, c.Y);

        public static bool IsWorldWalkable(bool[,] grid, WorldPoint w) => IsWalkable(grid, WorldToCell(w));

        public static GridCell FindNearestWalkable(bool[,] grid, GridCell origin)
        {
            int ox = ClampInt(origin.X, 0, GridW - 1);
            int oy = ClampInt(origin.Y, 0, GridH - 1);
            if (IsWalkable(grid, ox, oy)) return new GridCell(ox, oy);

            int maxR = Math.Max(GridW, GridH);
            for (int r = 1; r < maxR; r++)
            {
                for (int dx = -r; dx <= r; dx++)
                {
                    if (IsWalkable(grid, ox + dx, oy - r)) return new GridCell(ox + dx, oy - r);
                    if (IsWalkable(grid, ox + dx, oy + r)) return new GridCell(ox + dx, oy + r);
                }
                for (int dy = -r + 1; dy <= r - 1; dy++)
                {
                    if (IsWalkable(grid, ox - r, oy + dy)) return new GridCell(ox - r, oy + dy);
                    if (IsWalkable(grid, ox + r, oy + dy)) return new GridCell(ox + r, oy + dy);
                }
            }
            return new GridCell(GridW / 2, GridH / 3);
        }

        public static bool CanLine(bool[,] grid, WorldPoint a, WorldPoint b)
        {
            if (grid == null) return false;
            float dx = b.X - a.X;
            float dy = b.Y - a.Y;
            float dist = (float)Math.Sqrt(dx * dx + dy * dy);
            if (dist < 0.001f) return IsWorldWalkable(grid, b);

            const float step = 0.055f;
            int samples = Math.Max(2, (int)Math.Ceiling(dist / step));
            GridCell prev = WorldToCell(a);
            if (!IsWalkable(grid, prev)) return false;

            for (int i = 1; i <= samples; i++)
            {
                float t = (float)i / samples;
                GridCell cur = WorldToCell(new WorldPoint(a.X + dx * t, a.Y + dy * t));
                if (!IsWalkable(grid, cur)) return false;
                if (cur.X != prev.X && cur.Y != prev.Y)
                {
                    if (!IsWalkable(grid, cur.X, prev.Y) || !IsWalkable(grid, prev.X, cur.Y))
                        return false;
                }
                prev = cur;
            }
            return true;
        }

        public static void FindPath(bool[,] grid, WorldPoint startWorld, WorldPoint goalWorld, List<WorldPoint> outWaypoints)
        {
            outWaypoints.Clear();
            if (grid == null) return;

            goalWorld = ClampStage(goalWorld);
            bool goalDirectlyWalkable = IsWorldWalkable(grid, goalWorld);
            GridCell goalCell = goalDirectlyWalkable
                ? WorldToCell(goalWorld)
                : FindNearestWalkable(grid, WorldToCell(goalWorld));
            WorldPoint exactGoal = goalDirectlyWalkable ? goalWorld : CellToWorld(goalCell);

            if (WorldPoint.SqrDistance(startWorld, exactGoal) < 0.0025f) return;

            // 1. Official Flash fast path: direct straight line if unobstructed
            if (IsWorldWalkable(grid, startWorld) && CanLine(grid, startWorld, exactGoal))
            {
                outWaypoints.Add(exactGoal);
                return;
            }

            // 2. Binary-heap 8-direction A* on 120x70 grid
            GridCell startCell = FindNearestWalkable(grid, WorldToCell(startWorld));
            if (startCell == goalCell)
            {
                if (WorldPoint.SqrDistance(startWorld, exactGoal) >= 0.0025f)
                    outWaypoints.Add(exactGoal);
                return;
            }

            int total = GridW * GridH;
            int[] cameFrom = new int[total];
            float[] gScore = new float[total];
            bool[] closed = new bool[total];
            for (int i = 0; i < total; i++)
            {
                cameFrom[i] = -1;
                gScore[i] = float.MaxValue;
            }

            int startIdx = startCell.Y * GridW + startCell.X;
            int goalIdx = goalCell.Y * GridW + goalCell.X;
            gScore[startIdx] = 0f;

            var heapIdx = new List<int>(256);
            var heapF = new List<float>(256);
            HeapPush(heapIdx, heapF, startIdx, Octile(startCell.X, startCell.Y, goalCell.X, goalCell.Y));

            int bestIdx = startIdx;
            float bestH = Octile(startCell.X, startCell.Y, goalCell.X, goalCell.Y);

            while (heapIdx.Count > 0)
            {
                int curIdx = HeapPop(heapIdx, heapF);
                if (closed[curIdx]) continue;
                closed[curIdx] = true;

                int cx = curIdx % GridW;
                int cy = curIdx / GridW;
                float ch = Octile(cx, cy, goalCell.X, goalCell.Y);
                if (ch < bestH)
                {
                    bestH = ch;
                    bestIdx = curIdx;
                }
                if (curIdx == goalIdx)
                {
                    bestIdx = goalIdx;
                    break;
                }

                for (int d = 0; d < 8; d++)
                {
                    int nx = cx + DirX[d];
                    int ny = cy + DirY[d];
                    if (!IsWalkable(grid, nx, ny)) continue;
                    if (d >= 4 && (!IsWalkable(grid, cx + DirX[d], cy) || !IsWalkable(grid, cx, cy + DirY[d])))
                        continue;

                    int nIdx = ny * GridW + nx;
                    if (closed[nIdx]) continue;

                    float ng = gScore[curIdx] + DirCost[d];
                    if (ng < gScore[nIdx])
                    {
                        cameFrom[nIdx] = curIdx;
                        gScore[nIdx] = ng;
                        HeapPush(heapIdx, heapF, nIdx, ng + Octile(nx, ny, goalCell.X, goalCell.Y));
                    }
                }
            }

            if (bestIdx == startIdx) return;

            var raw = new List<WorldPoint>(64);
            int trace = bestIdx;
            while (trace != -1 && trace != startIdx)
            {
                raw.Add(CellToWorld(new GridCell(trace % GridW, trace / GridW)));
                trace = cameFrom[trace];
            }
            raw.Reverse();
            if (raw.Count > 0 && bestIdx == goalIdx && goalDirectlyWalkable)
                raw[raw.Count - 1] = exactGoal;

            // 3. Greedy string-pulling (taut path simplification using CanLine)
            WorldPoint anchor = IsWorldWalkable(grid, startWorld) ? startWorld : CellToWorld(startCell);
            int cursor = 0;
            while (cursor < raw.Count)
            {
                int farthest = cursor;
                for (int j = raw.Count - 1; j > cursor; j--)
                {
                    if (CanLine(grid, anchor, raw[j]))
                    {
                        farthest = j;
                        break;
                    }
                }
                WorldPoint wp = raw[farthest];
                if (WorldPoint.SqrDistance(anchor, wp) >= 0.0004f)
                    outWaypoints.Add(wp);
                anchor = wp;
                cursor = farthest + 1;
            }
        }

        public static void ResolveFacing(float dx, float dy, ref bool right, ref bool back)
        {
            if (dx * dx + dy * dy < 1e-6f) return;
            float ax = Math.Abs(dx);
            float ay = Math.Abs(dy);
            if (ax > 0.015f) right = dx > 0f;
            if (ay > 0.015f && ay >= ax * 0.085f) back = dy > 0f;
        }

        static float Octile(int x0, int y0, int x1, int y1)
        {
            int ax = Math.Abs(x1 - x0);
            int ay = Math.Abs(y1 - y0);
            return (ax + ay) + (1.41421356f - 2f) * Math.Min(ax, ay);
        }

        static void HeapPush(List<int> idxList, List<float> fList, int idx, float f)
        {
            int i = idxList.Count;
            idxList.Add(idx);
            fList.Add(f);
            while (i > 0)
            {
                int parent = (i - 1) >> 1;
                if (fList[parent] <= f) break;
                idxList[i] = idxList[parent];
                fList[i] = fList[parent];
                i = parent;
            }
            idxList[i] = idx;
            fList[i] = f;
        }

        static int HeapPop(List<int> idxList, List<float> fList)
        {
            int result = idxList[0];
            int last = idxList.Count - 1;
            int idx = idxList[last];
            float f = fList[last];
            idxList.RemoveAt(last);
            fList.RemoveAt(last);
            if (last > 0)
            {
                int i = 0;
                int half = last >> 1;
                while (i < half)
                {
                    int child = (i << 1) + 1;
                    int right = child + 1;
                    if (right < last && fList[right] < fList[child]) child = right;
                    if (f <= fList[child]) break;
                    idxList[i] = idxList[child];
                    fList[i] = fList[child];
                    i = child;
                }
                idxList[i] = idx;
                fList[i] = f;
            }
            return result;
        }
    }
}
