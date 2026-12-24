using System;
using System.Collections.Generic;
using UnityEngine;
using VanguardArena.Core.Math;
using VanguardArena.Core.Pathfinding;
using VanguardArena.Core.Spatial;
using VanguardArena.Runtime.Rendering;

namespace VanguardArena.Runtime.Systems
{
    public sealed class DestructibleCrate
    {
        public GameObject Root;
        public SpriteRenderer Renderer;
        public Vec2 Position;
        public float Radius;
        public float Hp;
        public float FlashTimer;
        public bool Alive;
    }

    /// <summary>
    /// Renders authentic Bang Bang battlefield maps (Frozen Fortress / Jungle Ruins),
    /// synchronizes pixel-accurate map.json obstacle rects with AStarPathfinder,
    /// manages destructible wooden supply crates, and draws optional SpatialHashGrid/A* debug lines.
    /// </summary>
    public sealed class ArenaGridMap : MonoBehaviour
    {
        [Serializable]
        private sealed class MapCollisionDocument
        {
            public MapEntryJson[] maps;
        }

        [Serializable]
        private sealed class MapEntryJson
        {
            public string id;
            public string name;
            public string bgResource;
            public float imgW;
            public float imgH;
            public BlockJson[] blocks;
            public CrateJson[] crates;
        }

        [Serializable]
        private sealed class BlockJson
        {
            public float cx;
            public float cy;
            public float w;
            public float h;
        }

        [Serializable]
        private sealed class CrateJson
        {
            public int tid;
            public float cx;
            public float cy;
        }

        private int _width = 36;
        private int _height = 26;
        private float _tileSize = 1.0f;
        private float _halfWorldWidth = 18f;
        private float _halfWorldHeight = 13.68f;

        private AStarPathfinder _pathfinder;
        private readonly List<Rect> _obstacleRects = new List<Rect>(32);
        private readonly List<DestructibleCrate> _crates = new List<DestructibleCrate>(16);

        private MapCollisionDocument _mapsDoc;
        private BangBangAtlasLibrary _atlas;
        private ProceduralSpriteLibrary _procedural;
        private SpriteRenderer _bgRenderer;
        private Transform _cratesRoot;
        private int _activeMapIndex;

        private Transform _debugRoot;
        private readonly List<LineRenderer> _cellLines = new List<LineRenderer>(96);
        private readonly List<LineRenderer> _pathLines = new List<LineRenderer>(16);
        private readonly List<LineRenderer> _obstacleLines = new List<LineRenderer>(20);
        private readonly List<GridCoord> _activeCellsBuffer = new List<GridCoord>(128);
        private Material _lineMaterial;

        public float HalfWorldWidth => _halfWorldWidth;
        public float HalfWorldHeight => _halfWorldHeight;
        public float TileSize => _tileSize;
        public AStarPathfinder Pathfinder => _pathfinder;
        public int ActiveMapIndex => _activeMapIndex;
        public string ActiveMapName => _activeMapIndex == 1 ? "Jungle Ruins" : "Frozen Fortress";

        public void Initialize(BangBangAtlasLibrary atlas, ProceduralSpriteLibrary procedural)
        {
            _atlas = atlas;
            _procedural = procedural;

            TextAsset mapJson = Resources.Load<TextAsset>("Art/maps_collision");
            if (mapJson != null)
            {
                _mapsDoc = JsonUtility.FromJson<MapCollisionDocument>(mapJson.text);
            }

            var bgGo = new GameObject("BattlefieldBackground");
            bgGo.transform.SetParent(transform, false);
            _bgRenderer = bgGo.AddComponent<SpriteRenderer>();
            _bgRenderer.sortingOrder = -30;

            _cratesRoot = new GameObject("DestructibleCrates").transform;
            _cratesRoot.SetParent(transform, false);

            InitializeDebugVisuals();
            LoadBattlefieldMap(0);
        }

        public void LoadBattlefieldMap(int mapIndex)
        {
            _activeMapIndex = (_mapsDoc != null && _mapsDoc.maps != null && _mapsDoc.maps.Length > 0)
                ? Mathf.Clamp(mapIndex, 0, _mapsDoc.maps.Length - 1)
                : 0;

            ClearCrates();
            _obstacleRects.Clear();

            MapEntryJson entry = (_mapsDoc != null && _mapsDoc.maps != null && _mapsDoc.maps.Length > 0)
                ? _mapsDoc.maps[_activeMapIndex]
                : null;

            float imgW = entry != null && entry.imgW > 1f ? entry.imgW : 1800f;
            float imgH = entry != null && entry.imgH > 1f ? entry.imgH : 1368f;

            // Fixed 36 world units wide -> preserves exact painted aspect ratio with crisp tank proportions
            float worldW = 36f;
            float worldH = worldW * (imgH / imgW);
            _halfWorldWidth = worldW * 0.5f;
            _halfWorldHeight = worldH * 0.5f;

            _tileSize = 1.0f;
            _width = Mathf.Max(20, Mathf.CeilToInt(worldW / _tileSize));
            _height = Mathf.Max(16, Mathf.CeilToInt(worldH / _tileSize));
            _pathfinder = new AStarPathfinder(_width, _height);

            // Render painted battlefield map sprite scaled exactly to worldW x worldH
            Sprite mapSprite = _activeMapIndex == 1 ? _atlas.Map1Background : _atlas.Map4Background;
            if (mapSprite != null)
            {
                _bgRenderer.sprite = mapSprite;
                Vector2 spriteSize = mapSprite.bounds.size;
                _bgRenderer.transform.localScale = new Vector3(worldW / spriteSize.x, worldH / spriteSize.y, 1f);
                _bgRenderer.transform.position = Vector3.zero;
            }
            else
            {
                _bgRenderer.sprite = _procedural.FloorTileSprite;
                _bgRenderer.drawMode = SpriteDrawMode.Tiled;
                _bgRenderer.size = new Vector2(worldW, worldH);
            }

            if (entry != null && entry.blocks != null)
            {
                for (int i = 0; i < entry.blocks.Length; i++)
                {
                    BlockJson b = entry.blocks[i];
                    // Map top-left pixel coords (0..imgW, 0..imgH) -> Unity centered world coords
                    float wx = ((b.cx / imgW) - 0.5f) * worldW;
                    float wy = (0.5f - (b.cy / imgH)) * worldH;
                    // Fit tightly (0.94x) to painted landmarks so tanks never clip ice spires or citadels
                    float ww = (b.w / imgW) * worldW * 0.94f;
                    float wh = (b.h / imgH) * worldH * 0.94f;
                    var rect = new Rect(wx - (ww * 0.5f), wy - (wh * 0.5f), ww, wh);
                    _obstacleRects.Add(rect);
                    // Pad A* blocked cells by 0.38u so paths curve cleanly around painted silhouettes
                    RasterizeRectToPathfinder(rect, 0.38f);
                }
            }

            RefreshDebugObstacleLines();

            if (entry != null && entry.crates != null)
            {
                for (int i = 0; i < entry.crates.Length; i++)
                {
                    CrateJson c = entry.crates[i];
                    float wx = ((c.cx / imgW) - 0.5f) * worldW;
                    float wy = (0.5f - (c.cy / imgH)) * worldH;
                    var pos = new Vec2(wx, wy);
                    if (IsPointBlocked(pos, 0.5f) || pos.SqrMagnitude < 6.0f) continue;
                    SpawnCrate(c.tid, pos);
                }
            }
        }

        public void ResetCratesForNewRun()
        {
            LoadBattlefieldMap(_activeMapIndex);
        }

        public void TickCrates(float dt)
        {
            for (int i = 0; i < _crates.Count; i++)
            {
                DestructibleCrate c = _crates[i];
                if (!c.Alive || c.FlashTimer <= 0f) continue;
                c.FlashTimer -= dt;
                if (c.FlashTimer <= 0f && c.Renderer != null)
                {
                    c.Renderer.color = Color.white;
                }
            }
        }

        /// <summary>
        /// Checks projectile hit against destructible supply crates. Returns true if a crate absorbed the hit.
        /// </summary>
        public bool TryDamageCrateAt(Vec2 pos, float hitRadius, float damage, out bool destroyed, out Vec2 cratePos)
        {
            destroyed = false;
            cratePos = Vec2.Zero;

            for (int i = 0; i < _crates.Count; i++)
            {
                DestructibleCrate c = _crates[i];
                if (!c.Alive) continue;
                float r = c.Radius + hitRadius;
                if (Vec2.DistanceSquared(pos, c.Position) <= r * r)
                {
                    c.Hp -= damage;
                    c.FlashTimer = 0.08f;
                    if (c.Renderer != null) c.Renderer.color = new Color(1f, 0.72f, 0.45f, 1f);
                    cratePos = c.Position;

                    if (c.Hp <= 0f)
                    {
                        c.Alive = false;
                        if (c.Root != null) c.Root.SetActive(false);
                        destroyed = true;
                    }

                    return true;
                }
            }

            return false;
        }

        public GridCoord WorldToGrid(Vec2 worldPos)
        {
            int gx = Mathf.FloorToInt((worldPos.X + _halfWorldWidth) / _tileSize);
            int gy = Mathf.FloorToInt((worldPos.Y + _halfWorldHeight) / _tileSize);
            return new GridCoord(Mathf.Clamp(gx, 0, _width - 1), Mathf.Clamp(gy, 0, _height - 1));
        }

        public Vec2 GridToWorldCenter(GridCoord coord)
        {
            float wx = -_halfWorldWidth + ((coord.X + 0.5f) * _tileSize);
            float wy = -_halfWorldHeight + ((coord.Y + 0.5f) * _tileSize);
            return new Vec2(wx, wy);
        }

        public bool IsPointBlocked(Vec2 worldPos, float margin = 0f)
        {
            float edgeInset = 1.25f + margin;
            if (Mathf.Abs(worldPos.X) > _halfWorldWidth - edgeInset ||
                Mathf.Abs(worldPos.Y) > _halfWorldHeight - edgeInset)
            {
                return true;
            }

            for (int i = 0; i < _obstacleRects.Count; i++)
            {
                Rect r = _obstacleRects[i];
                if (worldPos.X >= r.xMin - margin && worldPos.X <= r.xMax + margin &&
                    worldPos.Y >= r.yMin - margin && worldPos.Y <= r.yMax + margin)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Zero-GC segment clearance test against map obstacles so AI skips A* when direct LOS is clear.
        /// </summary>
        public bool HasDirectLineOfSight(Vec2 from, Vec2 to, float radius)
        {
            Vec2 delta = to - from;
            float distSq = delta.SqrMagnitude;
            if (distSq < 0.25f) return true;

            float dist = Mathf.Sqrt(distSq);
            int steps = Mathf.Clamp(Mathf.CeilToInt(dist / 0.85f), 2, 24);
            float inv = 1f / steps;
            float margin = radius * 0.92f;

            for (int s = 1; s < steps; s++)
            {
                float t = s * inv;
                float px = from.X + (delta.X * t);
                float py = from.Y + (delta.Y * t);
                for (int i = 0; i < _obstacleRects.Count; i++)
                {
                    Rect r = _obstacleRects[i];
                    if (px >= r.xMin - margin && px <= r.xMax + margin &&
                        py >= r.yMin - margin && py <= r.yMax + margin)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        public Vec2 ResolveMovementCollision(Vec2 position, float radius)
        {
            float maxX = _halfWorldWidth - radius - 1.25f;
            float maxY = _halfWorldHeight - radius - 1.25f;
            float px = Mathf.Clamp(position.X, -maxX, maxX);
            float py = Mathf.Clamp(position.Y, -maxY, maxY);

            for (int i = 0; i < _obstacleRects.Count; i++)
            {
                Rect rect = _obstacleRects[i];
                float closestX = Mathf.Clamp(px, rect.xMin, rect.xMax);
                float closestY = Mathf.Clamp(py, rect.yMin, rect.yMax);
                float dx = px - closestX;
                float dy = py - closestY;
                float distSq = (dx * dx) + (dy * dy);

                if (distSq < radius * radius)
                {
                    if (distSq > 1e-6f)
                    {
                        float dist = Mathf.Sqrt(distSq);
                        float push = radius - dist;
                        px += (dx / dist) * push;
                        py += (dy / dist) * push;
                    }
                    else
                    {
                        float leftPen = Mathf.Abs(px - rect.xMin);
                        float rightPen = Mathf.Abs(rect.xMax - px);
                        float bottomPen = Mathf.Abs(py - rect.yMin);
                        float topPen = Mathf.Abs(rect.yMax - py);
                        float minPen = Mathf.Min(Mathf.Min(leftPen, rightPen), Mathf.Min(bottomPen, topPen));
                        if (minPen == leftPen) px = rect.xMin - radius;
                        else if (minPen == rightPen) px = rect.xMax + radius;
                        else if (minPen == bottomPen) py = rect.yMin - radius;
                        else py = rect.yMax + radius;
                    }
                }
            }

            // Push gently out of live destructible crates
            for (int i = 0; i < _crates.Count; i++)
            {
                DestructibleCrate c = _crates[i];
                if (!c.Alive) continue;
                float minDist = radius + c.Radius;
                float dx = px - c.Position.X;
                float dy = py - c.Position.Y;
                float dSq = (dx * dx) + (dy * dy);
                if (dSq < minDist * minDist && dSq > 1e-5f)
                {
                    float d = Mathf.Sqrt(dSq);
                    float push = minDist - d;
                    px += (dx / d) * push;
                    py += (dy / d) * push;
                }
            }

            return new Vec2(Mathf.Clamp(px, -maxX, maxX), Mathf.Clamp(py, -maxY, maxY));
        }

        public Vec2 SamplePerimeterSpawnPoint(float entityRadius)
        {
            for (int attempt = 0; attempt < 32; attempt++)
            {
                int side = UnityEngine.Random.Range(0, 4);
                float inset = 1.95f;
                float x, y;
                switch (side)
                {
                    case 0:
                        x = UnityEngine.Random.Range(-_halfWorldWidth + inset, _halfWorldWidth - inset);
                        y = _halfWorldHeight - inset;
                        break;
                    case 1:
                        x = UnityEngine.Random.Range(-_halfWorldWidth + inset, _halfWorldWidth - inset);
                        y = -_halfWorldHeight + inset;
                        break;
                    case 2:
                        x = -_halfWorldWidth + inset;
                        y = UnityEngine.Random.Range(-_halfWorldHeight + inset, _halfWorldHeight - inset);
                        break;
                    default:
                        x = _halfWorldWidth - inset;
                        y = UnityEngine.Random.Range(-_halfWorldHeight + inset, _halfWorldHeight - inset);
                        break;
                }

                var pt = new Vec2(x, y);
                if (!IsPointBlocked(pt, entityRadius + 0.15f))
                {
                    return pt;
                }
            }

            return new Vec2(0f, _halfWorldHeight - 2.1f);
        }

        public void SetDebugVisible(bool visible)
        {
            if (_debugRoot != null) _debugRoot.gameObject.SetActive(visible);
        }

        public void RenderDebugOverlay<T>(
            SpatialHashGrid<T> spatialGrid,
            List<List<GridCoord>> samplePaths) where T : class, ISpatialEntity
        {
            if (_debugRoot == null || !_debugRoot.gameObject.activeSelf) return;

            spatialGrid.CopyActiveCellCoords(_activeCellsBuffer);
            float cs = spatialGrid.CellSize;
            int cellDrawCount = Mathf.Min(_activeCellsBuffer.Count, _cellLines.Count);

            for (int i = 0; i < _cellLines.Count; i++)
            {
                LineRenderer lr = _cellLines[i];
                if (i >= cellDrawCount)
                {
                    lr.enabled = false;
                    continue;
                }

                GridCoord cell = _activeCellsBuffer[i];
                float x0 = cell.X * cs;
                float y0 = cell.Y * cs;
                float x1 = x0 + cs;
                float y1 = y0 + cs;

                lr.enabled = true;
                lr.positionCount = 5;
                lr.SetPosition(0, new Vector3(x0, y0, -0.2f));
                lr.SetPosition(1, new Vector3(x1, y0, -0.2f));
                lr.SetPosition(2, new Vector3(x1, y1, -0.2f));
                lr.SetPosition(3, new Vector3(x0, y1, -0.2f));
                lr.SetPosition(4, new Vector3(x0, y0, -0.2f));
            }

            int pathDrawCount = samplePaths == null ? 0 : Mathf.Min(samplePaths.Count, _pathLines.Count);
            for (int i = 0; i < _pathLines.Count; i++)
            {
                LineRenderer lr = _pathLines[i];
                if (i >= pathDrawCount || samplePaths[i] == null || samplePaths[i].Count < 2)
                {
                    lr.enabled = false;
                    continue;
                }

                List<GridCoord> path = samplePaths[i];
                lr.enabled = true;
                lr.positionCount = path.Count;
                for (int p = 0; p < path.Count; p++)
                {
                    Vec2 w = GridToWorldCenter(path[p]);
                    lr.SetPosition(p, new Vector3(w.X, w.Y, -0.35f));
                }
            }
        }

        private void RasterizeRectToPathfinder(Rect rect, float pad = 0f)
        {
            GridCoord minCell = WorldToGrid(new Vec2(rect.xMin - pad, rect.yMin - pad));
            GridCoord maxCell = WorldToGrid(new Vec2(rect.xMax + pad, rect.yMax + pad));
            for (int gy = minCell.Y; gy <= maxCell.Y; gy++)
            {
                for (int gx = minCell.X; gx <= maxCell.X; gx++)
                {
                    _pathfinder.SetBlocked(gx, gy, true);
                }
            }
        }

        private void RefreshDebugObstacleLines()
        {
            for (int i = 0; i < _obstacleLines.Count; i++)
            {
                LineRenderer lr = _obstacleLines[i];
                if (i >= _obstacleRects.Count)
                {
                    lr.enabled = false;
                    continue;
                }

                Rect r = _obstacleRects[i];
                lr.enabled = true;
                lr.positionCount = 5;
                lr.SetPosition(0, new Vector3(r.xMin, r.yMin, -0.25f));
                lr.SetPosition(1, new Vector3(r.xMax, r.yMin, -0.25f));
                lr.SetPosition(2, new Vector3(r.xMax, r.yMax, -0.25f));
                lr.SetPosition(3, new Vector3(r.xMin, r.yMax, -0.25f));
                lr.SetPosition(4, new Vector3(r.xMin, r.yMin, -0.25f));
            }
        }

        private void SpawnCrate(int templetId, Vec2 position)
        {
            Sprite spr = _atlas.GetCrate(templetId);
            if (spr == null) return;

            var go = new GameObject($"Crate_{templetId}");
            go.transform.SetParent(_cratesRoot, false);
            go.transform.position = new Vector3(position.X, position.Y, 0f);
            float scale = (templetId == 2005 || templetId == 2006) ? 0.92f : 0.78f;
            go.transform.localScale = new Vector3(scale, scale, 1f);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = spr;
            sr.sortingOrder = -2;

            _crates.Add(new DestructibleCrate
            {
                Root = go,
                Renderer = sr,
                Position = position,
                Radius = (templetId == 2005 || templetId == 2006) ? 0.78f : 0.56f,
                Hp = 55f,
                Alive = true
            });
        }

        private void ClearCrates()
        {
            for (int i = 0; i < _crates.Count; i++)
            {
                if (_crates[i].Root != null) Destroy(_crates[i].Root);
            }

            _crates.Clear();
        }

        private void InitializeDebugVisuals()
        {
            _lineMaterial = new Material(Shader.Find("Sprites/Default"));
            _debugRoot = new GameObject("DebugOverlay").transform;
            _debugRoot.SetParent(transform, false);

            for (int i = 0; i < 96; i++)
            {
                _cellLines.Add(CreateDebugLine($"SpatialCell_{i}", 0.055f, new Color(0.10f, 0.95f, 0.60f, 0.45f), 25));
            }

            for (int i = 0; i < 14; i++)
            {
                _pathLines.Add(CreateDebugLine($"AStarPath_{i}", 0.075f, new Color(1.0f, 0.85f, 0.15f, 0.85f), 26));
            }

            for (int i = 0; i < 20; i++)
            {
                _obstacleLines.Add(CreateDebugLine($"ObstacleRect_{i}", 0.065f, new Color(1.0f, 0.34f, 0.36f, 0.72f), 25));
            }

            _debugRoot.gameObject.SetActive(false);
        }

        private LineRenderer CreateDebugLine(string lineName, float width, Color color, int sortingOrder)
        {
            var go = new GameObject(lineName);
            go.transform.SetParent(_debugRoot, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.material = _lineMaterial;
            lr.useWorldSpace = true;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.startColor = color;
            lr.endColor = color;
            lr.sortingOrder = sortingOrder;
            lr.enabled = false;
            return lr;
        }
    }
}
