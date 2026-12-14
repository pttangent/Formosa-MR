using System;
using UnityEngine;

namespace Formosa.MR.AdaptiveBubble
{
    /// <summary>
    /// The bubble workspace split into nx × ny × nz cells (Pelosi et al. 2024: 8 × 8 × 4; x = left→right,
    /// y = down→up, z = near→far). Actions are the paper's six moves between neighbouring cells.
    /// Any axis may be 1 (tabletop = nx × 1 × nz, vertical wall = nx × ny × 1).
    /// </summary>
    [Serializable]
    public sealed class WorkspaceGrid
    {
        public enum Action { Up = 0, Down = 1, Right = 2, Left = 3, Forward = 4, Backward = 5 }
        public const int ActionCount = 6;

        public readonly int nx, ny, nz;
        public int Count => nx * ny * nz;

        public WorkspaceGrid(int nx, int ny, int nz)
        {
            if (nx < 1 || ny < 1 || nz < 1) throw new ArgumentException("grid dims must be >= 1");
            this.nx = nx; this.ny = ny; this.nz = nz;
        }

        public int Index(int x, int y, int z) => (z * ny + y) * nx + x;

        public Vector3Int Coord(int i) => new Vector3Int(i % nx, i / nx % ny, i / (nx * ny));

        public bool InBounds(int x, int y, int z) => x >= 0 && y >= 0 && z >= 0 && x < nx && y < ny && z < nz;

        /// <summary>Neighbour reached by an action, or -1 when it leaves the grid.</summary>
        public int Move(int cell, Action a)
        {
            var c = Coord(cell);
            switch (a)
            {
                case Action.Up: c.y++; break;
                case Action.Down: c.y--; break;
                case Action.Right: c.x++; break;
                case Action.Left: c.x--; break;
                case Action.Forward: c.z++; break;
                default: c.z--; break;
            }
            return InBounds(c.x, c.y, c.z) ? Index(c.x, c.y, c.z) : -1;
        }

        /// <summary>Cell centre inside a box given by its min corner and size (any frame).</summary>
        public Vector3 Centre(int cell, Vector3 min, Vector3 size)
        {
            var c = Coord(cell);
            return min + new Vector3(size.x * (c.x + 0.5f) / nx, size.y * (c.y + 0.5f) / ny, size.z * (c.z + 0.5f) / nz);
        }
    }
}
