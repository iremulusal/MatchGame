using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace Match3.Core
{
    public class PuzzleGrid : MonoBehaviour
    {
        [Header("Grid Settings")]
        [SerializeField] private int width = 8;
        [SerializeField] private int height = 8;
        [SerializeField] private float cellSize = 1f;

        [Header("Animation")]
        [SerializeField] private float swapDuration = 0.2f;
        [SerializeField] private float fallSpeed = 15f;
        [SerializeField] private float rocketSpeed = 20f;

        [Header("Piece Settings")]
        [SerializeField] private PieceData[] pieceTypes;
        [SerializeField] private Transform piecesParent;

        [Header("Power-Up Sprites")]
        [SerializeField] private Sprite rocketHSprite;
        [SerializeField] private Sprite rocketVSprite;
        [SerializeField] private Sprite propellerSprite;
        [SerializeField] private Sprite bombSprite;
        [SerializeField] private Sprite lightBallSprite;

        [Header("References")]
        [SerializeField] private PiecePool piecePool;

        [Header("Debug")]
        [SerializeField] private bool showDebug = true;

        public enum PowerUpType { None, RocketH, RocketV, Propeller, Bomb, LightBall }

        private class Cell
        {
            public int type = -1;
            public PieceView view;
            public PowerUpType powerUp;
            public bool IsEmpty => view == null;
            public bool HasPowerUp => powerUp != PowerUpType.None;
            public bool IsNormal => view != null && powerUp == PowerUpType.None && type >= 0;
        }

        private Cell[,] grid;
        private Camera cam;
        private bool busy;
        private Vector2Int? sel, swapA, swapB;
        private bool dragging;
        private float downTime;
        private int score, combo, moves;
        private List<string> logs = new List<string>();
        
        // === SPRITE CACHE (Memory leak önleme) ===
        private Sprite _cachedSmallGlow;
        private Sprite _cachedGlow;
        private Sprite _cachedRing;
        
        // === PARTICLE POOL ===
        private Queue<GameObject> _particlePool = new Queue<GameObject>();
        private const int PARTICLE_POOL_SIZE = 50;
        
        // === REUSABLE COLLECTIONS (GC önleme) ===
        private List<Vector2Int> _tempPositions = new List<Vector2Int>(16);
        private List<(GameObject obj, SpriteRenderer sr, float offset)> _tempParticleList = new List<(GameObject, SpriteRenderer, float)>(4);

        void Awake()
        {
            cam = Camera.main;
            grid = new Cell[width, height];
            for (int x = 0; x < width; x++)
                for (int y = 0; y < height; y++)
                    grid[x, y] = new Cell();
            
            // Sprite'ları önceden oluştur (memory leak önleme)
            InitializeSpriteCache();
            
            // Particle pool'u doldur
            InitializeParticlePool();
        }
        
        void InitializeSpriteCache()
        {
            _cachedSmallGlow = CreateSmallGlowSpriteInternal();
            _cachedGlow = CreateGlowSpriteInternal();
            _cachedRing = CreateRingSpriteInternal();
        }
        
        void InitializeParticlePool()
        {
            for (int i = 0; i < PARTICLE_POOL_SIZE; i++)
            {
                var obj = new GameObject("PooledParticle");
                obj.transform.SetParent(transform);
                var sr = obj.AddComponent<SpriteRenderer>();
                sr.sprite = _cachedSmallGlow;
                sr.sortingOrder = 150;
                obj.SetActive(false);
                _particlePool.Enqueue(obj);
            }
        }
        
        GameObject GetPooledParticle()
        {
            if (_particlePool.Count > 0)
            {
                var obj = _particlePool.Dequeue();
                obj.SetActive(true);
                return obj;
            }
            // Pool boşsa yeni oluştur (nadiren olmalı)
            var newObj = new GameObject("PooledParticle");
            newObj.transform.SetParent(transform);
            var sr = newObj.AddComponent<SpriteRenderer>();
            sr.sprite = _cachedSmallGlow;
            sr.sortingOrder = 150;
            return newObj;
        }
        
        void ReturnParticleToPool(GameObject obj)
        {
            if (obj == null) return;
            obj.SetActive(false);
            obj.transform.SetParent(transform);
            _particlePool.Enqueue(obj);
        }

        void Start() => NewGame();
        
        private bool _powerUpsDirty = true; // Powerup değişikliği oldu mu?
        private float _lastParticleCheck = 0f;
        private const float PARTICLE_CHECK_INTERVAL = 0.1f; // 100ms'de bir kontrol et
        
        void Update() 
        { 
            if (!busy) HandleInput();
            
            // Particle kontrolünü throttle et - her frame değil
            if (_powerUpsDirty || Time.time - _lastParticleCheck > PARTICLE_CHECK_INTERVAL)
            {
                CheckPowerUpParticles();
                _lastParticleCheck = Time.time;
                _powerUpsDirty = false;
            }
        }
        
        // Powerup değiştiğinde çağır
        void MarkPowerUpsDirty() => _powerUpsDirty = true;
        
        // Aktif parçacık efektleri olan powerup'ları takip et
        private HashSet<Vector2Int> activePowerUpParticles = new HashSet<Vector2Int>();
        
        void CheckPowerUpParticles()
        {
            // Kaldırılması gerekenleri bul
            _tempPositions.Clear();
            foreach (var pos in activePowerUpParticles)
            {
                if (pos.x >= width || pos.y >= height || 
                    grid[pos.x, pos.y].IsEmpty || !grid[pos.x, pos.y].HasPowerUp)
                {
                    _tempPositions.Add(pos);
                }
            }
            
            // Kaldır
            for (int i = 0; i < _tempPositions.Count; i++)
                activePowerUpParticles.Remove(_tempPositions[i]);
            
            // Yeni powerup'ları kontrol et
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    if (!grid[x, y].IsEmpty && grid[x, y].HasPowerUp)
                    {
                        var pos = new Vector2Int(x, y);
                        if (!activePowerUpParticles.Contains(pos))
                        {
                            activePowerUpParticles.Add(pos);
                            StartCoroutine(PowerUpShimmerFX(grid[x, y].view, grid[x, y].powerUp, pos));
                        }
                    }
                }
            }
        }



        #region Init
        public void NewGame()
        {
            StopAllCoroutines();
            for (int x = 0; x < width; x++)
                for (int y = 0; y < height; y++)
                {
                    if (grid[x, y].view != null) piecePool.Return(grid[x, y].view);
                    grid[x, y] = new Cell();
                }
            
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    Spawn(x, y, SafeType(x, y), false);
            
            score = combo = moves = 0;
            busy = false;
            logs.Clear();
        }

        int SafeType(int x, int y)
        {
            var bad = new List<int>();
            if (x >= 2 && grid[x-1, y].type == grid[x-2, y].type && grid[x-1, y].type >= 0) bad.Add(grid[x-1, y].type);
            if (y >= 2 && grid[x, y-1].type == grid[x, y-2].type && grid[x, y-1].type >= 0) bad.Add(grid[x, y-1].type);
            if (x >= 1 && y >= 1 && grid[x-1, y-1].type >= 0 && grid[x, y-1].type == grid[x-1, y-1].type && grid[x-1, y].type == grid[x-1, y-1].type) bad.Add(grid[x-1, y-1].type);
            var good = Enumerable.Range(0, pieceTypes.Length).Where(i => !bad.Contains(i)).ToList();
            return good.Count > 0 ? good[Random.Range(0, good.Count)] : Random.Range(0, pieceTypes.Length);
        }

        void Spawn(int x, int y, int type, bool animate)
        {
            Vector3 pos = animate ? GridToWorld(x, height + 2) : GridToWorld(x, y);
            var v = piecePool.Get(pieceTypes[type], pos, piecesParent);
            v.Initialize(x, y, type);
            grid[x, y].type = type;
            grid[x, y].view = v;
            grid[x, y].powerUp = PowerUpType.None;
        }
        #endregion

        #region Input
        void HandleInput()
        {
            if (Input.GetMouseButtonDown(0))
            {
                var c = ScreenToGrid(Input.mousePosition);
                if (c.HasValue && !grid[c.Value.x, c.Value.y].IsEmpty)
                {
                    sel = c;
                    dragging = true;
                    downTime = Time.time;
                    grid[c.Value.x, c.Value.y].view?.SetSelected(true);
                }
            }
            else if (Input.GetMouseButton(0) && dragging && sel.HasValue)
            {
                var c = ScreenToGrid(Input.mousePosition);
                if (c.HasValue && c != sel && Mathf.Abs(c.Value.x - sel.Value.x) + Mathf.Abs(c.Value.y - sel.Value.y) == 1)
                {
                    grid[sel.Value.x, sel.Value.y].view?.SetSelected(false);
                    StartCoroutine(DoSwap(sel.Value, c.Value));
                    dragging = false;
                    sel = null;
                }
            }
            else if (Input.GetMouseButtonUp(0))
            {
                if (sel.HasValue)
                {
                    grid[sel.Value.x, sel.Value.y].view?.SetSelected(false);
                    if (Time.time - downTime < 0.15f && grid[sel.Value.x, sel.Value.y].HasPowerUp)
                        StartCoroutine(TapPU(sel.Value));
                }
                dragging = false;
                sel = null;
            }
        }

        Vector2Int? ScreenToGrid(Vector3 s)
        {
            Vector3 w = cam.ScreenToWorldPoint(s);
            int x = Mathf.RoundToInt((w.x - transform.position.x) / cellSize + (width - 1) * 0.5f);
            int y = Mathf.RoundToInt((w.y - transform.position.y) / cellSize + (height - 1) * 0.5f);
            return (x >= 0 && x < width && y >= 0 && y < height) ? new Vector2Int(x, y) : (Vector2Int?)null;
        }

        Vector3 GridToWorld(int x, int y) => transform.position + new Vector3((x - (width - 1) * 0.5f) * cellSize, (y - (height - 1) * 0.5f) * cellSize, 0);
        #endregion

        #region Swap
        IEnumerator DoSwap(Vector2Int a, Vector2Int b)
        {
            busy = true;
            swapA = a; swapB = b;

            var pu1 = grid[a.x, a.y].powerUp;
            var pu2 = grid[b.x, b.y].powerUp;
            int c1 = grid[a.x, a.y].type;
            int c2 = grid[b.x, b.y].type;

            // Combo
            if (pu1 != PowerUpType.None && pu2 != PowerUpType.None)
            {
                yield return AnimSwap(a, b);
                yield return PUCombo(a, b, pu1, pu2);
                yield return Cascade();
                SnapAllPiecesToGrid();
                busy = false;
                yield break;
            }

            // LightBall + Normal
            if (pu1 == PowerUpType.LightBall && c2 >= 0) { yield return AnimSwap(a, b); yield return LightBall(b, c2); yield return Cascade(); SnapAllPiecesToGrid(); busy = false; yield break; }
            if (pu2 == PowerUpType.LightBall && c1 >= 0) { yield return AnimSwap(a, b); yield return LightBall(a, c1); yield return Cascade(); SnapAllPiecesToGrid(); busy = false; yield break; }

            // Other PU + Normal
            if (pu1 != PowerUpType.None) { yield return AnimSwap(a, b); yield return ActivatePU(b, -1); yield return Cascade(); SnapAllPiecesToGrid(); busy = false; yield break; }
            if (pu2 != PowerUpType.None) { yield return AnimSwap(a, b); yield return ActivatePU(a, -1); yield return Cascade(); SnapAllPiecesToGrid(); busy = false; yield break; }

            // Normal
            yield return AnimSwap(a, b);
            var m = FindMatches();
            if (m.Count > 0) { moves++; combo = 0; yield return Process(m); yield return Cascade(); }
            else { yield return AnimSwap(a, b); }
            SnapAllPiecesToGrid();
            busy = false;
        }

        IEnumerator AnimSwap(Vector2Int a, Vector2Int b)
        {
            // ÖNCE view referanslarını ve başlangıç pozisyonlarını al
            var va = grid[a.x, a.y].view;
            var vb = grid[b.x, b.y].view;
            Vector3 startA = GridToWorld(a.x, a.y);  // A'nın şu anki pozisyonu
            Vector3 startB = GridToWorld(b.x, b.y);  // B'nin şu anki pozisyonu
            
            // SONRA grid verisini swap et
            var temp = grid[a.x, a.y];
            grid[a.x, a.y] = grid[b.x, b.y];
            grid[b.x, b.y] = temp;
            
            // Animasyon: A -> B pozisyonuna, B -> A pozisyonuna
            float t = 0;
            while (t < swapDuration)
            {
                t += Time.deltaTime;
                float p = t / swapDuration;
                if (va) va.transform.position = Vector3.Lerp(startA, startB, p);  // A, B'ye gidiyor
                if (vb) vb.transform.position = Vector3.Lerp(startB, startA, p);  // B, A'ya gidiyor
                yield return null;
            }
            
            // Final pozisyonlar
            if (va) va.transform.position = startB;
            if (vb) vb.transform.position = startA;
        }
        #endregion

        #region Match
        List<(List<Vector2Int> cells, int color, PowerUpType pu, Vector2Int puPos)> FindMatches()
        {
            var line = new HashSet<Vector2Int>();
            var squares = new List<HashSet<Vector2Int>>();

            // Horizontal
            for (int y = 0; y < height; y++)
            {
                int x = 0;
                while (x < width)
                {
                    if (!grid[x, y].IsNormal) { x++; continue; }
                    int t = grid[x, y].type, s = x;
                    while (x < width && grid[x, y].IsNormal && grid[x, y].type == t) x++;
                    if (x - s >= 3) for (int i = s; i < x; i++) line.Add(new Vector2Int(i, y));
                }
            }

            // Vertical
            for (int x = 0; x < width; x++)
            {
                int y = 0;
                while (y < height)
                {
                    if (!grid[x, y].IsNormal) { y++; continue; }
                    int t = grid[x, y].type, s = y;
                    while (y < height && grid[x, y].IsNormal && grid[x, y].type == t) y++;
                    if (y - s >= 3) for (int i = s; i < y; i++) line.Add(new Vector2Int(x, i));
                }
            }

            // 2x2
            for (int x = 0; x < width - 1; x++)
                for (int y = 0; y < height - 1; y++)
                    if (grid[x, y].IsNormal)
                    {
                        int t = grid[x, y].type;
                        if (grid[x+1, y].IsNormal && grid[x+1, y].type == t &&
                            grid[x, y+1].IsNormal && grid[x, y+1].type == t &&
                            grid[x+1, y+1].IsNormal && grid[x+1, y+1].type == t)
                            squares.Add(new HashSet<Vector2Int> { new Vector2Int(x, y), new Vector2Int(x+1, y), new Vector2Int(x, y+1), new Vector2Int(x+1, y+1) });
                    }

            var all = new HashSet<Vector2Int>(line);
            foreach (var sq in squares) foreach (var c in sq) all.Add(c);
            if (all.Count == 0) return new List<(List<Vector2Int>, int, PowerUpType, Vector2Int)>();

            var groups = new List<(List<Vector2Int>, int, PowerUpType, Vector2Int)>();
            var done = new HashSet<Vector2Int>();

            foreach (var cell in all)
            {
                if (done.Contains(cell)) continue;
                int color = grid[cell.x, cell.y].type;
                var g = new List<Vector2Int>();
                var q = new Queue<Vector2Int>();
                q.Enqueue(cell);
                while (q.Count > 0)
                {
                    var c = q.Dequeue();
                    if (done.Contains(c) || !all.Contains(c) || grid[c.x, c.y].type != color) continue;
                    done.Add(c);
                    g.Add(c);
                    if (c.x > 0) q.Enqueue(new Vector2Int(c.x - 1, c.y));
                    if (c.x < width - 1) q.Enqueue(new Vector2Int(c.x + 1, c.y));
                    if (c.y > 0) q.Enqueue(new Vector2Int(c.x, c.y - 1));
                    if (c.y < height - 1) q.Enqueue(new Vector2Int(c.x, c.y + 1));
                }
                if (g.Count >= 3) groups.Add(Analyze(g, color, line, squares));
            }
            return groups;
        }

        (List<Vector2Int>, int, PowerUpType, Vector2Int) Analyze(List<Vector2Int> cells, int color, HashSet<Vector2Int> line, List<HashSet<Vector2Int>> squares)
        {
            var rows = new Dictionary<int, List<int>>();
            var cols = new Dictionary<int, List<int>>();
            foreach (var c in cells)
            {
                if (!rows.ContainsKey(c.y)) rows[c.y] = new List<int>();
                if (!cols.ContainsKey(c.x)) cols[c.x] = new List<int>();
                rows[c.y].Add(c.x);
                cols[c.x].Add(c.y);
            }

            int mH = 0, mV = 0, mHY = -1, mVX = -1;
            List<int> mHXs = null, mVYs = null;
            foreach (var kv in rows) { var r = Run(kv.Value); if (r.Count > mH) { mH = r.Count; mHY = kv.Key; mHXs = r; } }
            foreach (var kv in cols) { var r = Run(kv.Value); if (r.Count > mV) { mV = r.Count; mVX = kv.Key; mVYs = r; } }

            Vector2Int Best(List<Vector2Int> cs) { foreach (var c in cs) { if (swapA.HasValue && c == swapA.Value) return c; if (swapB.HasValue && c == swapB.Value) return c; } return cs[cs.Count / 2]; }

            if (mH >= 5) return (cells, color, PowerUpType.LightBall, Best(mHXs.Select(xx => new Vector2Int(xx, mHY)).ToList()));
            if (mV >= 5) return (cells, color, PowerUpType.LightBall, Best(mVYs.Select(yy => new Vector2Int(mVX, yy)).ToList()));
            if (mH >= 3 && mV >= 3 && mHXs != null && mVYs != null && mHXs.Contains(mVX) && mVYs.Contains(mHY))
                return (cells, color, PowerUpType.Bomb, new Vector2Int(mVX, mHY));
            
            var cellSet = new HashSet<Vector2Int>(cells);
            foreach (var sq in squares) if (sq.All(c => cellSet.Contains(c))) return (cells, color, PowerUpType.Propeller, sq.First());
            
            if (mH >= 4) return (cells, color, PowerUpType.RocketH, Best(mHXs.Select(xx => new Vector2Int(xx, mHY)).ToList()));
            if (mV >= 4) return (cells, color, PowerUpType.RocketV, Best(mVYs.Select(yy => new Vector2Int(mVX, yy)).ToList()));

            return (cells, color, PowerUpType.None, cells[0]);
        }

        List<int> Run(List<int> s)
        {
            s = s.OrderBy(v => v).ToList();
            var best = new List<int>();
            var cur = new List<int> { s[0] };
            for (int i = 1; i < s.Count; i++)
            {
                if (s[i] == s[i - 1] + 1) cur.Add(s[i]);
                else { if (cur.Count > best.Count) best = new List<int>(cur); cur = new List<int> { s[i] }; }
            }
            return cur.Count > best.Count ? cur : best;
        }
        #endregion

        #region Process
        IEnumerator Process(List<(List<Vector2Int> cells, int color, PowerUpType pu, Vector2Int puPos)> matches)
        {
            combo++;
            foreach (var m in matches)
            {
                Log($"Match {m.cells.Count}, PU:{m.pu}");
                foreach (var p in m.cells) if (!(m.pu != PowerUpType.None && p == m.puPos)) Destroy(p);
                if (m.pu != PowerUpType.None)
                {
                    grid[m.puPos.x, m.puPos.y].powerUp = m.pu;
                    if (m.pu == PowerUpType.LightBall) grid[m.puPos.x, m.puPos.y].type = -1;
                    SetPUSprite(m.puPos, m.pu);
                    grid[m.puPos.x, m.puPos.y].view?.PlayCreateEffect();
                }
                score += m.cells.Count * 10 * combo;
            }
            yield return new WaitForSeconds(0.15f);
        }

        void Destroy(Vector2Int p)
        {
            if (grid[p.x, p.y].IsEmpty) return;
            grid[p.x, p.y].view?.PlayDestroyEffect();
            StartCoroutine(ReturnLater(grid[p.x, p.y].view, 0.12f));
            grid[p.x, p.y] = new Cell();
        }

        IEnumerator ReturnLater(PieceView v, float d) { yield return new WaitForSeconds(d); if (v) piecePool.Return(v); }

        void SetPUSprite(Vector2Int p, PowerUpType t)
        {
            Sprite s = t switch { 
                PowerUpType.RocketH => rocketHSprite, 
                PowerUpType.RocketV => rocketVSprite, 
                PowerUpType.Propeller => propellerSprite, 
                PowerUpType.Bomb => bombSprite, 
                PowerUpType.LightBall => lightBallSprite, 
                _ => null 
            };
            if (s && grid[p.x, p.y].view) 
            {
                grid[p.x, p.y].view.SetSprite(s);
                // PowerUp etrafında dönen parçacıklar başlat
                StartPowerUpParticles(p, t);
            }
        }
        #endregion

        #region Cascade - BASIT VE GUVENILIR
        IEnumerator Cascade()
        {
            int iteration = 0;
            bool changed = true;
            
            while (changed && iteration < 100)
            {
                iteration++;
                changed = false;

                // 1. ADIM: Grid verilerini düzenle ve animasyon bilgilerini topla
                var fallAnimations = new List<(PieceView view, Vector3 startPos, Vector3 endPos)>();
                
                for (int x = 0; x < width; x++)
                {
                    // Mevcut parçaları topla (alttan üste)
                    var columnPieces = new List<Cell>();
                    for (int y = 0; y < height; y++)
                    {
                        if (!grid[x, y].IsEmpty)
                        {
                            columnPieces.Add(grid[x, y]);
                        }
                    }

                    // Sütunu temizle
                    for (int y = 0; y < height; y++)
                        grid[x, y] = new Cell();

                    // Mevcut parçaları alta yerleştir
                    for (int i = 0; i < columnPieces.Count; i++)
                    {
                        grid[x, i] = columnPieces[i];
                        
                        if (columnPieces[i].view != null)
                        {
                            Vector3 currentPos = columnPieces[i].view.transform.position;
                            Vector3 targetPos = GridToWorld(x, i);
                            
                            // Sadece hareket etmesi gerekenler için animasyon ekle
                            if (Vector3.Distance(currentPos, targetPos) > 0.01f)
                            {
                                // KRITIK: PieceView'ın kendi animasyonunu durdur!
                                columnPieces[i].view.StopAnimation();
                                fallAnimations.Add((columnPieces[i].view, currentPos, targetPos));
                            }
                        }
                    }

                    // Eksik hücrelere yeni parça ekle
                    int newPieceCount = 0;
                    for (int y = columnPieces.Count; y < height; y++)
                    {
                        int type = Random.Range(0, pieceTypes.Length);
                        
                        // Yeni parça yukarıdan spawn olsun
                        Vector3 spawnPos = GridToWorld(x, height + newPieceCount);
                        Vector3 targetPos = GridToWorld(x, y);
                        newPieceCount++;
                        
                        var v = piecePool.Get(pieceTypes[type], spawnPos, piecesParent);
                        v.Initialize(x, y, type);
                        v.StopAnimation(); // Animasyonu durdur - biz kontrol edeceğiz
                        
                        grid[x, y].type = type;
                        grid[x, y].view = v;
                        grid[x, y].powerUp = PowerUpType.None;
                        
                        fallAnimations.Add((v, spawnPos, targetPos));
                        changed = true;
                    }

                    if (columnPieces.Count < height) 
                        changed = true;
                }

                // 2. ADIM: Animasyonları çalıştır (PieceView kullanmadan, doğrudan transform)
                if (fallAnimations.Count > 0)
                {
                    // En uzun mesafeyi bul
                    float maxDist = 0f;
                    foreach (var anim in fallAnimations)
                    {
                        float dist = Vector3.Distance(anim.startPos, anim.endPos);
                        if (dist > maxDist) maxDist = dist;
                    }
                    
                    float duration = Mathf.Max(0.15f, maxDist / fallSpeed);
                    float elapsed = 0f;
                    
                    while (elapsed < duration)
                    {
                        elapsed += Time.deltaTime;
                        float t = Mathf.Clamp01(elapsed / duration);
                        float eased = 1f - (1f - t) * (1f - t); // ease-out
                        
                        foreach (var anim in fallAnimations)
                        {
                            if (anim.view != null && anim.view.gameObject.activeSelf)
                            {
                                anim.view.transform.position = Vector3.Lerp(anim.startPos, anim.endPos, eased);
                            }
                        }
                        yield return null;
                    }
                    
                    // Animasyon bitti - KESIN pozisyonlara snap
                    foreach (var anim in fallAnimations)
                    {
                        if (anim.view != null && anim.view.gameObject.activeSelf)
                        {
                            anim.view.transform.position = anim.endPos;
                        }
                    }
                }

                // 3. ADIM: Tüm grid'i doğrula ve düzelt
                for (int x = 0; x < width; x++)
                {
                    for (int y = 0; y < height; y++)
                    {
                        // Boş hücre varsa doldur
                        if (grid[x, y].IsEmpty)
                        {
                            Debug.LogError($"[Cascade] Empty cell at ({x},{y}) - emergency fix!");
                            int type = Random.Range(0, pieceTypes.Length);
                            var v = piecePool.Get(pieceTypes[type], GridToWorld(x, y), piecesParent);
                            v.Initialize(x, y, type);
                            v.StopAnimation();
                            grid[x, y].type = type;
                            grid[x, y].view = v;
                            grid[x, y].powerUp = PowerUpType.None;
                            changed = true;
                        }
                        
                        // Pozisyonu zorla düzelt
                        if (grid[x, y].view != null)
                        {
                            grid[x, y].view.transform.position = GridToWorld(x, y);
                        }
                    }
                }

                yield return new WaitForSeconds(0.05f);

                // 4. ADIM: Yeni eşleşme kontrolü
                var matches = FindMatches();
                if (matches.Count > 0)
                {
                    yield return Process(matches);
                    changed = true;
                }
            }
            
            // SON KONTROL: Her şeyi zorla yerine koy
            SnapAllPiecesToGrid();
        }
        
        // Yardımcı fonksiyon - tüm parçaları grid pozisyonlarına zorla
        void SnapAllPiecesToGrid()
        {
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    if (grid[x, y].view != null)
                    {
                        grid[x, y].view.StopAnimation();
                        grid[x, y].view.transform.position = GridToWorld(x, y);
                    }
                }
            }
        }
        #endregion

        #region Power-Ups
        IEnumerator TapPU(Vector2Int p)
        {
            busy = true;
            var t = grid[p.x, p.y].powerUp;
            if (t == PowerUpType.LightBall) yield return LightBall(p, CommonColor());
            else yield return ActivatePU(p, -1);
            yield return Cascade();
            SnapAllPiecesToGrid();
            busy = false;
        }

        IEnumerator ActivatePU(Vector2Int p, int color)
        {
            if (grid[p.x, p.y].IsEmpty) yield break;
            var t = grid[p.x, p.y].powerUp;
            if (t == PowerUpType.None) yield break;
            Log($"Activate {t}");
            switch (t)
            {
                case PowerUpType.RocketH: yield return RocketH(p); break;
                case PowerUpType.RocketV: yield return RocketV(p); break;
                case PowerUpType.Bomb: yield return Bomb(p); break;
                case PowerUpType.Propeller: yield return Propeller(p); break;
                case PowerUpType.LightBall: yield return LightBall(p, color >= 0 ? color : CommonColor()); break;
            }
        }
        
        // Hızlı versiyon - LB+Other combo için (paralel patlama)
        IEnumerator ActivatePUFast(Vector2Int p)
        {
            if (grid[p.x, p.y].IsEmpty) yield break;
            var t = grid[p.x, p.y].powerUp;
            if (t == PowerUpType.None) yield break;
            
            switch (t)
            {
                case PowerUpType.RocketH: StartCoroutine(RocketHFast(p)); break;
                case PowerUpType.RocketV: StartCoroutine(RocketVFast(p)); break;
                case PowerUpType.Bomb: StartCoroutine(BombFast(p)); break;
                case PowerUpType.Propeller: StartCoroutine(PropellerFast(p)); break;
                default: Destroy(p); break;
            }
            yield break;
        }
        
        // Hızlı roket - animasyonsuz
        IEnumerator RocketHFast(Vector2Int p)
        {
            Destroy(p);
            for (int x = 0; x < width; x++) 
                if (!grid[x, p.y].IsEmpty && !grid[x, p.y].HasPowerUp) 
                    Destroy(new Vector2Int(x, p.y));
            yield break;
        }
        
        IEnumerator RocketVFast(Vector2Int p)
        {
            Destroy(p);
            for (int y = 0; y < height; y++) 
                if (!grid[p.x, y].IsEmpty && !grid[p.x, y].HasPowerUp) 
                    Destroy(new Vector2Int(p.x, y));
            yield break;
        }
        
        IEnumerator BombFast(Vector2Int p)
        {
            Destroy(p);
            for (int dx = -2; dx <= 2; dx++)
                for (int dy = -2; dy <= 2; dy++)
                {
                    int nx = p.x + dx, ny = p.y + dy;
                    if (nx >= 0 && nx < width && ny >= 0 && ny < height && !grid[nx, ny].IsEmpty && !grid[nx, ny].HasPowerUp)
                        Destroy(new Vector2Int(nx, ny));
                }
            yield break;
        }
        
        IEnumerator PropellerFast(Vector2Int p)
        {
            var view = grid[p.x, p.y].view;
            grid[p.x, p.y] = new Cell();
            var target = RandomCell();
            if (target.x >= 0 && !grid[target.x, target.y].IsEmpty)
                Destroy(target);
            if (view) piecePool.Return(view);
            yield break;
        }

        IEnumerator RocketH(Vector2Int p)
        {
            Vector3 center = GridToWorld(p.x, p.y);
            Destroy(p);
            
            // Trail efektleri oluştur
            var trailL = CreateTrail(center, Color.yellow);
            var trailR = CreateTrail(center, Color.yellow);
            
            var chains = new List<Vector2Int>();
            float duration = 0.3f;
            float elapsed = 0;
            
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / duration;
                float dist = t * width * cellSize;
                
                if (trailL) trailL.transform.position = center + Vector3.left * dist;
                if (trailR) trailR.transform.position = center + Vector3.right * dist;
                
                // Parçaları yok et
                for (int x = 0; x < width; x++)
                {
                    float xPos = GridToWorld(x, p.y).x;
                    if ((xPos >= center.x - dist && xPos <= center.x + dist) && !grid[x, p.y].IsEmpty)
                    {
                        if (grid[x, p.y].HasPowerUp && !(x == p.x && p.y == p.y))
                            chains.Add(new Vector2Int(x, p.y));
                        else if (!grid[x, p.y].HasPowerUp)
                            Destroy(new Vector2Int(x, p.y));
                    }
                }
                yield return null;
            }
            
            if (trailL) Destroy(trailL);
            if (trailR) Destroy(trailR);
            
            // Chain reactions
            foreach (var c in chains)
                if (!grid[c.x, c.y].IsEmpty && grid[c.x, c.y].HasPowerUp)
                {
                    yield return ActivatePU(c, -1);
                }
        }

        IEnumerator RocketV(Vector2Int p)
        {
            Vector3 center = GridToWorld(p.x, p.y);
            Destroy(p);
            
            var trailU = CreateTrail(center, Color.yellow);
            var trailD = CreateTrail(center, Color.yellow);
            if (trailU) trailU.transform.rotation = Quaternion.Euler(0, 0, 90);
            if (trailD) trailD.transform.rotation = Quaternion.Euler(0, 0, 90);
            
            var chains = new List<Vector2Int>();
            float duration = 0.3f;
            float elapsed = 0;
            
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / duration;
                float dist = t * height * cellSize;
                
                if (trailU) trailU.transform.position = center + Vector3.up * dist;
                if (trailD) trailD.transform.position = center + Vector3.down * dist;
                
                for (int y = 0; y < height; y++)
                {
                    float yPos = GridToWorld(p.x, y).y;
                    if ((yPos >= center.y - dist && yPos <= center.y + dist) && !grid[p.x, y].IsEmpty)
                    {
                        if (grid[p.x, y].HasPowerUp && !(p.x == p.x && y == p.y))
                            chains.Add(new Vector2Int(p.x, y));
                        else if (!grid[p.x, y].HasPowerUp)
                            Destroy(new Vector2Int(p.x, y));
                    }
                }
                yield return null;
            }
            
            if (trailU) Destroy(trailU);
            if (trailD) Destroy(trailD);
            
            foreach (var c in chains)
                if (!grid[c.x, c.y].IsEmpty && grid[c.x, c.y].HasPowerUp)
                    yield return ActivatePU(c, -1);
        }

        IEnumerator Bomb(Vector2Int p)
        {
            Vector3 center = GridToWorld(p.x, p.y);
            Destroy(p);
            
            // Patlama efekti
            StartCoroutine(ExplosionFX(center, 3f));
            
            var chains = new List<Vector2Int>();
            
            // Dalga dalga patlat (5x5 alan)
            for (int ring = 1; ring <= 2; ring++)
            {
                for (int dx = -2; dx <= 2; dx++)
                {
                    for (int dy = -2; dy <= 2; dy++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != ring) continue;
                        
                        int nx = p.x + dx, ny = p.y + dy;
                        if (nx >= 0 && nx < width && ny >= 0 && ny < height && !grid[nx, ny].IsEmpty)
                        {
                            if (grid[nx, ny].HasPowerUp)
                                chains.Add(new Vector2Int(nx, ny));
                            else
                                Destroy(new Vector2Int(nx, ny));
                        }
                    }
                }
                yield return new WaitForSeconds(0.05f);
            }
            
            yield return new WaitForSeconds(0.1f);
            
            foreach (var c in chains)
                if (!grid[c.x, c.y].IsEmpty && grid[c.x, c.y].HasPowerUp)
                {
                    yield return ActivatePU(c, -1);
                }
        }

        IEnumerator LightBall(Vector2Int p, int color)
        {
            Vector3 center = GridToWorld(p.x, p.y);
            
            // Glow efekti
            StartCoroutine(GlowFX(center));
            
            // Önce tüm hedefleri topla
            var targets = new List<Vector2Int>();
            var chainPUs = new List<Vector2Int>();
            
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    if (x == p.x && y == p.y) continue;
                    if (grid[x, y].IsEmpty) continue;
                    
                    if (grid[x, y].type == color)
                    {
                        if (grid[x, y].HasPowerUp)
                            chainPUs.Add(new Vector2Int(x, y));
                        else
                            targets.Add(new Vector2Int(x, y));
                    }
                }
            }
            
            Log($"LightBall color={color}, targets={targets.Count}");
            Destroy(p);
            
            // Işın efekti ile hedefleri yok et
            Color rayColor = color >= 0 && color < pieceTypes.Length ? pieceTypes[color].Color : Color.magenta;
            foreach (var t in targets)
            {
                if (!grid[t.x, t.y].IsEmpty)
                {
                    StartCoroutine(RayFX(center, GridToWorld(t.x, t.y), rayColor));
                    yield return new WaitForSeconds(0.03f);
                    Destroy(t);
                }
            }
            
            yield return new WaitForSeconds(0.15f);
            
            // Chain reaction
            foreach (var pu in chainPUs)
                if (!grid[pu.x, pu.y].IsEmpty && grid[pu.x, pu.y].HasPowerUp)
                {
                    yield return ActivatePU(pu, color);
                    yield return new WaitForSeconds(0.05f);
                }
        }

        IEnumerator Propeller(Vector2Int p)
        {
            Vector3 start = GridToWorld(p.x, p.y);
            var view = grid[p.x, p.y].view;
            
            // Komşuları yok et
            Vector2Int[] nb = { new Vector2Int(p.x-1, p.y), new Vector2Int(p.x+1, p.y), new Vector2Int(p.x, p.y-1), new Vector2Int(p.x, p.y+1) };
            var chains = new List<Vector2Int>();
            
            foreach (var n in nb) 
            {
                if (n.x >= 0 && n.x < width && n.y >= 0 && n.y < height && !grid[n.x, n.y].IsEmpty)
                {
                    if (grid[n.x, n.y].HasPowerUp)
                        chains.Add(n);
                    else
                        Destroy(n);
                }
            }
            
            // Grid'den kaldır ama view'ı tutmaya devam et
            grid[p.x, p.y] = new Cell();
            
            // Rastgele hedef seç ve uç
            var target = RandomCell();
            if (target.x >= 0 && view != null)
            {
                Vector3 end = GridToWorld(target.x, target.y);
                Vector3 mid = (start + end) / 2 + Vector3.up * 2f;
                
                float duration = 0.4f;
                float elapsed = 0;
                
                while (elapsed < duration)
                {
                    elapsed += Time.deltaTime;
                    float t = elapsed / duration;
                    float u = 1 - t;
                    
                    // Bezier eğrisi
                    view.transform.position = u * u * start + 2 * u * t * mid + t * t * end;
                    view.transform.Rotate(0, 0, 1200 * Time.deltaTime);
                    yield return null;
                }
                
                // Hedefi yok et
                if (!grid[target.x, target.y].IsEmpty)
                {
                    if (grid[target.x, target.y].HasPowerUp)
                        chains.Add(target);
                    else
                        Destroy(target);
                }
            }
            
            if (view) piecePool.Return(view);
            
            // Chain reaction
            foreach (var c in chains)
                if (!grid[c.x, c.y].IsEmpty && grid[c.x, c.y].HasPowerUp)
                    yield return ActivatePU(c, -1);
        }
        #endregion

        #region Combos
        IEnumerator PUCombo(Vector2Int a, Vector2Int b, PowerUpType t1, PowerUpType t2)
        {
            Log($"Combo: {t1} + {t2}");
            
            // === ÇARPIŞMA EFEKTİ ===
            Vector3 midPoint = (GridToWorld(a.x, a.y) + GridToWorld(b.x, b.y)) / 2f;
            StartCoroutine(PowerUpCollisionFX(midPoint, t1, t2));
            yield return new WaitForSeconds(0.15f);
            
            // LB + LB = Tüm tahtayı temizle
            if (t1 == PowerUpType.LightBall && t2 == PowerUpType.LightBall)
            {
                Destroy(a); 
                Destroy(b);
                yield return new WaitForSeconds(0.1f);
                
                // Tüm taşları yok et (ortadan dışa doğru dalga)
                int centerX = width / 2;
                int centerY = height / 2;
                int maxDist = Mathf.Max(width, height);
                
                for (int ring = 0; ring <= maxDist; ring++)
                {
                    bool anyDestroyed = false;
                    for (int x = 0; x < width; x++)
                    {
                        for (int y = 0; y < height; y++)
                        {
                            int dist = Mathf.Max(Mathf.Abs(x - centerX), Mathf.Abs(y - centerY));
                            if (dist == ring && !grid[x, y].IsEmpty)
                            {
                                Destroy(new Vector2Int(x, y));
                                anyDestroyed = true;
                            }
                        }
                    }
                    if (anyDestroyed) yield return new WaitForSeconds(0.03f);
                }
                yield return new WaitForSeconds(0.1f);
                yield break;
            }
            
            // LB + Other = Bir renkteki parçaları yok et + efekt
            if (t1 == PowerUpType.LightBall || t2 == PowerUpType.LightBall)
            {
                var other = t1 == PowerUpType.LightBall ? t2 : t1;
                int color = CommonColor();
                Destroy(a); 
                Destroy(b);
                
                // Önce tüm hedefleri topla
                var targets = new List<Vector2Int>();
                for (int x = 0; x < width; x++)
                    for (int y = 0; y < height; y++)
                        if (!grid[x, y].IsEmpty && grid[x, y].type == color && !grid[x, y].HasPowerUp)
                            targets.Add(new Vector2Int(x, y));
                
                yield return new WaitForSeconds(0.1f);
                
                // Her hedef için efekt uygula
                var destroyed = new HashSet<Vector2Int>();
                foreach (var t in targets)
                {
                    if (destroyed.Contains(t)) continue;
                    
                    if (other == PowerUpType.Bomb)
                    {
                        // 3x3 küçük patlama
                        StartCoroutine(ExplosionFX(GridToWorld(t.x, t.y), 1.5f));
                        for (int dx = -1; dx <= 1; dx++)
                            for (int dy = -1; dy <= 1; dy++)
                            {
                                int nx = t.x + dx, ny = t.y + dy;
                                if (nx >= 0 && nx < width && ny >= 0 && ny < height && !grid[nx, ny].IsEmpty && !destroyed.Contains(new Vector2Int(nx, ny)))
                                {
                                    destroyed.Add(new Vector2Int(nx, ny));
                                    Destroy(new Vector2Int(nx, ny));
                                }
                            }
                    }
                    else if (other == PowerUpType.RocketH || other == PowerUpType.RocketV)
                    {
                        // Yatay veya dikey çizgi (rastgele)
                        bool horizontal = (other == PowerUpType.RocketH) || (other == PowerUpType.Propeller && Random.value > 0.5f);
                        if (Random.value > 0.5f) horizontal = !horizontal; // Biraz rastgelelik
                        
                        StartCoroutine(RayFX(GridToWorld(t.x, t.y), GridToWorld(horizontal ? width-1 : t.x, horizontal ? t.y : height-1), Color.yellow));
                        StartCoroutine(RayFX(GridToWorld(t.x, t.y), GridToWorld(horizontal ? 0 : t.x, horizontal ? t.y : 0), Color.yellow));
                        
                        if (horizontal)
                        {
                            for (int x = 0; x < width; x++)
                                if (!grid[x, t.y].IsEmpty && !destroyed.Contains(new Vector2Int(x, t.y)))
                                {
                                    destroyed.Add(new Vector2Int(x, t.y));
                                    Destroy(new Vector2Int(x, t.y));
                                }
                        }
                        else
                        {
                            for (int y = 0; y < height; y++)
                                if (!grid[t.x, y].IsEmpty && !destroyed.Contains(new Vector2Int(t.x, y)))
                                {
                                    destroyed.Add(new Vector2Int(t.x, y));
                                    Destroy(new Vector2Int(t.x, y));
                                }
                        }
                    }
                    else
                    {
                        // Propeller veya diğer - sadece yok et
                        if (!destroyed.Contains(t))
                        {
                            destroyed.Add(t);
                            Destroy(t);
                        }
                    }
                    
                    yield return new WaitForSeconds(0.05f);
                }
                
                yield return new WaitForSeconds(0.2f);
                yield break;
            }
            
            // R + R = Çapraz
            bool isR1 = (t1 == PowerUpType.RocketH || t1 == PowerUpType.RocketV);
            bool isR2 = (t2 == PowerUpType.RocketH || t2 == PowerUpType.RocketV);
            if (isR1 && isR2)
            {
                Destroy(a); Destroy(b);
                // Yatay satır
                for (int x = 0; x < width; x++) 
                    if (!grid[x, a.y].IsEmpty && !grid[x, a.y].HasPowerUp) 
                        Destroy(new Vector2Int(x, a.y));
                // Dikey sütun
                for (int y = 0; y < height; y++) 
                    if (!grid[a.x, y].IsEmpty && !grid[a.x, y].HasPowerUp) 
                        Destroy(new Vector2Int(a.x, y));
                yield return new WaitForSeconds(0.2f);
                yield break;
            }
            
            // B + B = Mega bomba (9x9)
            if (t1 == PowerUpType.Bomb && t2 == PowerUpType.Bomb)
            {
                Destroy(a); Destroy(b);
                for (int dx = -4; dx <= 4; dx++)
                    for (int dy = -4; dy <= 4; dy++)
                    {
                        int nx = a.x + dx, ny = a.y + dy;
                        if (nx >= 0 && nx < width && ny >= 0 && ny < height && !grid[nx, ny].IsEmpty)
                            Destroy(new Vector2Int(nx, ny));
                    }
                yield return new WaitForSeconds(0.2f);
                yield break;
            }
            
            // R + B = 3 satır + 3 sütun
            if ((isR1 && t2 == PowerUpType.Bomb) || (isR2 && t1 == PowerUpType.Bomb))
            {
                Destroy(a); Destroy(b);
                for (int d = -1; d <= 1; d++)
                {
                    // 3 yatay satır
                    if (a.y + d >= 0 && a.y + d < height)
                        for (int x = 0; x < width; x++)
                            if (!grid[x, a.y + d].IsEmpty && !grid[x, a.y + d].HasPowerUp)
                                Destroy(new Vector2Int(x, a.y + d));
                    // 3 dikey sütun
                    if (a.x + d >= 0 && a.x + d < width)
                        for (int y = 0; y < height; y++)
                            if (!grid[a.x + d, y].IsEmpty && !grid[a.x + d, y].HasPowerUp)
                                Destroy(new Vector2Int(a.x + d, y));
                }
                yield return new WaitForSeconds(0.2f);
                yield break;
            }
            
            // P + P = 3 propeller
            if (t1 == PowerUpType.Propeller && t2 == PowerUpType.Propeller)
            {
                Destroy(a); Destroy(b);
                // 3 propeller uçar
                for (int i = 0; i < 3; i++)
                {
                    var target = RandomCell();
                    if (target.x >= 0 && !grid[target.x, target.y].IsEmpty)
                    {
                        yield return FlyToTarget(GridToWorld(a.x, a.y), target);
                        Destroy(target);
                    }
                    yield return new WaitForSeconds(0.1f);
                }
                yield break;
            }
            
            // P + R = Propeller roketi taşır, varınca roket patlar
            if ((t1 == PowerUpType.Propeller && isR2) || (t2 == PowerUpType.Propeller && isR1))
            {
                Destroy(a); Destroy(b);
                var target = RandomCell();
                if (target.x >= 0)
                {
                    yield return FlyToTarget(GridToWorld(a.x, a.y), target);
                    // Varınca hem yatay hem dikey roket patlar
                    yield return RocketComboAt(target);
                }
                yield break;
            }
            
            // P + B = Propeller bombayı taşır, varınca bomba patlar
            if ((t1 == PowerUpType.Propeller && t2 == PowerUpType.Bomb) || (t2 == PowerUpType.Propeller && t1 == PowerUpType.Bomb))
            {
                Destroy(a); Destroy(b);
                var target = RandomCell();
                if (target.x >= 0)
                {
                    yield return FlyToTarget(GridToWorld(a.x, a.y), target);
                    // Varınca bomba patlar
                    yield return BombAt(target);
                }
                yield break;
            }
            
            // Diğer combo'lar - basitçe ikisini de patlat
            Destroy(a); Destroy(b);
            yield return new WaitForSeconds(0.2f);
        }
        
        // Propeller uçuş animasyonu
        IEnumerator FlyToTarget(Vector3 start, Vector2Int target)
        {
            Vector3 end = GridToWorld(target.x, target.y);
            Vector3 mid = (start + end) / 2 + Vector3.up * 2f;
            
            var obj = GameObject.CreatePrimitive(PrimitiveType.Quad);
            obj.transform.position = start;
            obj.transform.localScale = Vector3.one * 0.6f;
            Destroy(obj.GetComponent<Collider>());
            obj.GetComponent<Renderer>().material = new Material(Shader.Find("Sprites/Default")) { color = Color.cyan };
            
            float duration = 0.35f;
            float elapsed = 0;
            
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / duration;
                float u = 1 - t;
                obj.transform.position = u * u * start + 2 * u * t * mid + t * t * end;
                obj.transform.Rotate(0, 0, 1200 * Time.deltaTime);
                yield return null;
            }
            
            Destroy(obj);
        }
        
        // Roket combo (+ şekli)
        IEnumerator RocketComboAt(Vector2Int p)
        {
            Vector3 center = GridToWorld(p.x, p.y);
            StartCoroutine(ExplosionFX(center, 2f));
            
            // Yatay
            for (int x = 0; x < width; x++)
                if (!grid[x, p.y].IsEmpty)
                    Destroy(new Vector2Int(x, p.y));
            // Dikey
            for (int y = 0; y < height; y++)
                if (!grid[p.x, y].IsEmpty)
                    Destroy(new Vector2Int(p.x, y));
            
            yield return new WaitForSeconds(0.15f);
        }
        
        // Bomba hedefte patlar
        IEnumerator BombAt(Vector2Int p)
        {
            Vector3 center = GridToWorld(p.x, p.y);
            StartCoroutine(ExplosionFX(center, 3.5f));
            
            // 5x5 alan
            for (int dx = -2; dx <= 2; dx++)
                for (int dy = -2; dy <= 2; dy++)
                {
                    int nx = p.x + dx, ny = p.y + dy;
                    if (nx >= 0 && nx < width && ny >= 0 && ny < height && !grid[nx, ny].IsEmpty)
                        Destroy(new Vector2Int(nx, ny));
                }
            
            yield return new WaitForSeconds(0.15f);
        }
        
        Vector2Int RandomCell()
        {
            var list = new List<Vector2Int>();
            for (int x = 0; x < width; x++)
                for (int y = 0; y < height; y++)
                    if (!grid[x, y].IsEmpty)
                        list.Add(new Vector2Int(x, y));
            return list.Count > 0 ? list[Random.Range(0, list.Count)] : new Vector2Int(-1, -1);
        }
        #endregion

        #region Util
        int CommonColor()
        {
            int[] cnt = new int[pieceTypes.Length];
            for (int x = 0; x < width; x++) for (int y = 0; y < height; y++) if (grid[x, y].IsNormal && grid[x, y].type >= 0) cnt[grid[x, y].type]++;
            int max = 0, col = 0;
            for (int i = 0; i < cnt.Length; i++) if (cnt[i] > max) { max = cnt[i]; col = i; }
            return col;
        }

        void Log(string m) { logs.Insert(0, m); if (logs.Count > 15) logs.RemoveAt(logs.Count - 1); Debug.Log($"[M3] {m}"); }
        
        // === FX FONKSİYONLARI ===
        GameObject CreateTrail(Vector3 pos, Color color)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Quad);
            obj.transform.position = pos + Vector3.back * 0.5f;
            obj.transform.localScale = new Vector3(1.2f, 0.4f, 1);
            Destroy(obj.GetComponent<Collider>());
            obj.GetComponent<Renderer>().material = new Material(Shader.Find("Sprites/Default")) { color = color };
            return obj;
        }
        
        IEnumerator ExplosionFX(Vector3 pos, float size)
        {
            // Modern patlama - flash + expanding ring + particles
            
            // 1. Bright flash
            var flash = new GameObject("ExpFlash");
            flash.transform.position = pos + Vector3.back * 0.5f;
            var flashSR = flash.AddComponent<SpriteRenderer>();
            flashSR.sprite = GetGlowSprite();
            flashSR.color = new Color(1f, 0.8f, 0.3f, 1f);
            flashSR.sortingOrder = 200;
            
            // 2. Shockwave ring
            var ring = new GameObject("ExpRing");
            ring.transform.position = pos + Vector3.back * 0.4f;
            var ringSR = ring.AddComponent<SpriteRenderer>();
            ringSR.sprite = GetRingSprite();
            ringSR.color = new Color(1f, 0.6f, 0.2f, 0.8f);
            ringSR.sortingOrder = 199;
            
            // 3. Secondary ring (daha yavaş)
            var ring2 = new GameObject("ExpRing2");
            ring2.transform.position = pos + Vector3.back * 0.3f;
            var ring2SR = ring2.AddComponent<SpriteRenderer>();
            ring2SR.sprite = GetRingSprite();
            ring2SR.color = new Color(1f, 0.4f, 0.1f, 0.5f);
            ring2SR.sortingOrder = 198;
            
            float duration = 0.3f;
            float elapsed = 0;
            
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / duration;
                
                // Flash: çok hızlı fade
                float flashAlpha = Mathf.Lerp(1f, 0f, t * 3f);
                float flashScale = Mathf.Lerp(0.5f, size * 0.8f, Mathf.Sqrt(t));
                flash.transform.localScale = Vector3.one * flashScale;
                flashSR.color = new Color(1f, 0.8f, 0.3f, Mathf.Clamp01(flashAlpha));
                
                // Ring 1: hızlı genişle
                float ringScale = Mathf.Lerp(0.2f, size * 1.2f, Mathf.Sqrt(t));
                float ringAlpha = Mathf.Lerp(0.8f, 0f, t);
                ring.transform.localScale = Vector3.one * ringScale;
                ringSR.color = new Color(1f, 0.6f, 0.2f, ringAlpha);
                
                // Ring 2: daha yavaş genişle
                float ring2Scale = Mathf.Lerp(0.1f, size * 0.9f, t);
                float ring2Alpha = Mathf.Lerp(0.5f, 0f, t * 1.5f);
                ring2.transform.localScale = Vector3.one * ring2Scale;
                ring2SR.color = new Color(1f, 0.4f, 0.1f, Mathf.Clamp01(ring2Alpha));
                
                yield return null;
            }
            
            Destroy(flash);
            Destroy(ring);
            Destroy(ring2);
        }
        
        IEnumerator GlowFX(Vector3 pos)
        {
            var glow = new GameObject("Glow");
            glow.transform.position = pos + Vector3.back * 0.5f;
            var glowSR = glow.AddComponent<SpriteRenderer>();
            glowSR.sprite = GetGlowSprite();
            glowSR.sortingOrder = 200;
            
            float elapsed = 0;
            while (elapsed < 0.3f)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / 0.3f;
                glow.transform.localScale = Vector3.one * (1.5f + Mathf.Sin(t * Mathf.PI * 4) * 0.3f);
                var c = Color.HSVToRGB((t * 2) % 1, 0.8f, 1);
                glowSR.color = new Color(c.r, c.g, c.b, 1 - t * 0.5f);
                yield return null;
            }
            Destroy(glow);
        }
        
        IEnumerator RayFX(Vector3 from, Vector3 to, Color color)
        {
            // Modern ray efekti - gradient trail
            var obj = new GameObject("Ray");
            var lr = obj.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.SetPosition(0, from);
            lr.SetPosition(1, from);
            lr.startWidth = 0.25f;
            lr.endWidth = 0.08f;
            lr.material = new Material(Shader.Find("Sprites/Default"));
            lr.sortingOrder = 100;
            
            // Gradient oluştur
            var gradient = new Gradient();
            gradient.SetKeys(
                new GradientColorKey[] { new GradientColorKey(color, 0f), new GradientColorKey(Color.white, 1f) },
                new GradientAlphaKey[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.3f, 1f) }
            );
            lr.colorGradient = gradient;
            
            float elapsed = 0;
            while (elapsed < 0.08f)
            {
                elapsed += Time.deltaTime;
                lr.SetPosition(1, Vector3.Lerp(from, to, elapsed / 0.08f));
                yield return null;
            }
            
            elapsed = 0;
            while (elapsed < 0.06f)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / 0.06f;
                lr.startWidth = Mathf.Lerp(0.25f, 0f, t);
                lr.endWidth = Mathf.Lerp(0.08f, 0f, t);
                yield return null;
            }
            Destroy(obj);
        }
        
        // === MODERN GÖRSEL EFEKTLER (Royal Match / Toon Blast tarzı) ===
        
        // PowerUp çarpışma efekti - parlak flash + shockwave
        IEnumerator PowerUpCollisionFX(Vector3 pos, PowerUpType t1, PowerUpType t2)
        {
            Color color1 = GetPowerUpColor(t1);
            Color color2 = GetPowerUpColor(t2);
            Color mixedColor = Color.Lerp(color1, color2, 0.5f);
            
            // Parlak flash sprite
            var flash = new GameObject("Flash");
            flash.transform.position = pos + Vector3.back * 0.5f;
            var flashSR = flash.AddComponent<SpriteRenderer>();
            flashSR.sprite = GetGlowSprite();
            flashSR.color = mixedColor;
            flashSR.sortingOrder = 200;
            
            // Shockwave ring
            var ring = new GameObject("Ring");
            ring.transform.position = pos + Vector3.back * 0.4f;
            var ringSR = ring.AddComponent<SpriteRenderer>();
            ringSR.sprite = GetRingSprite();
            ringSR.color = Color.white;
            ringSR.sortingOrder = 199;
            
            float duration = 0.25f;
            float elapsed = 0;
            
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / duration;
                
                // Flash: hızlı büyü ve sol
                float flashScale = Mathf.Lerp(0.5f, 2f, t * 2f);
                float flashAlpha = Mathf.Lerp(1f, 0f, t);
                flash.transform.localScale = Vector3.one * flashScale;
                flashSR.color = new Color(mixedColor.r, mixedColor.g, mixedColor.b, flashAlpha);
                
                // Ring: yavaş büyü ve sol
                float ringScale = Mathf.Lerp(0.3f, 3f, Mathf.Sqrt(t));
                float ringAlpha = Mathf.Lerp(0.8f, 0f, t);
                ring.transform.localScale = Vector3.one * ringScale;
                ringSR.color = new Color(1f, 1f, 1f, ringAlpha);
                
                yield return null;
            }
            
            Destroy(flash);
            Destroy(ring);
        }
        
        // PowerUp türüne göre renk
        Color GetPowerUpColor(PowerUpType type)
        {
            switch (type)
            {
                case PowerUpType.RocketH:
                case PowerUpType.RocketV:
                    return new Color(1f, 0.5f, 0.1f); // Turuncu
                case PowerUpType.Bomb:
                    return new Color(1f, 0.2f, 0.2f); // Kırmızı
                case PowerUpType.Propeller:
                    return new Color(0.3f, 0.8f, 1f); // Açık mavi
                case PowerUpType.LightBall:
                    return new Color(1f, 0.95f, 0.4f); // Altın sarısı
                default:
                    return Color.white;
            }
        }
        
        // PowerUp etrafında dönen küçük beyaz parçacıklar (POOLED)
        IEnumerator PowerUpShimmerFX(PieceView view, PowerUpType type, Vector2Int gridPos)
        {
            if (view == null) yield break;
            
            // 3-4 küçük beyaz parlak nokta
            int count = type == PowerUpType.LightBall ? 4 : 3;
            var particles = new List<(GameObject obj, SpriteRenderer sr, float offset)>(count);
            
            for (int i = 0; i < count; i++)
            {
                var p = GetPooledParticle(); // Pool'dan al
                var sr = p.GetComponent<SpriteRenderer>();
                sr.sprite = _cachedSmallGlow; // Cache'den sprite
                sr.sortingOrder = 150;
                particles.Add((p, sr, i * (360f / count)));
            }
            
            float time = 0;
            float radius = 0.35f;
            
            while (view != null && view.gameObject.activeSelf)
            {
                // Grid pozisyonunda hala powerup var mı kontrol et
                if (gridPos.x < 0 || gridPos.x >= width || gridPos.y < 0 || gridPos.y >= height ||
                    grid[gridPos.x, gridPos.y].view != view || grid[gridPos.x, gridPos.y].powerUp == PowerUpType.None)
                {
                    break;
                }
                
                time += Time.deltaTime;
                Vector3 center = view.transform.position;
                
                for (int i = 0; i < particles.Count; i++)
                {
                    var (obj, sr, offset) = particles[i];
                    float angle = (time * 90f + offset) * Mathf.Deg2Rad;
                    
                    // Yörüngede dön
                    obj.transform.position = center + new Vector3(
                        Mathf.Cos(angle) * radius,
                        Mathf.Sin(angle) * radius,
                        -0.1f
                    );
                    
                    // Hafif parlaklık değişimi
                    float alpha = 0.6f + Mathf.Sin(time * 5f + offset) * 0.3f;
                    float scale = 0.12f + Mathf.Sin(time * 4f + offset) * 0.03f;
                    obj.transform.localScale = Vector3.one * scale;
                    sr.color = new Color(1f, 1f, 1f, alpha);
                }
                
                yield return null;
            }
            
            // Temizlik - pool'a geri ver
            activePowerUpParticles.Remove(gridPos);
            foreach (var (obj, _, _) in particles)
                ReturnParticleToPool(obj);
        }
        
        // === CACHED SPRITE GETTERS ===
        Sprite GetSmallGlowSprite() => _cachedSmallGlow;
        Sprite GetGlowSprite() => _cachedGlow;
        Sprite GetRingSprite() => _cachedRing;
        
        // Küçük parlak nokta sprite (internal - sadece cache için)
        Sprite CreateSmallGlowSpriteInternal()
        {
            int size = 16;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            
            Vector2 center = new Vector2(size / 2f, size / 2f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), center) / (size / 2f);
                    float alpha = Mathf.Clamp01(1f - dist);
                    alpha = alpha * alpha; // Daha keskin merkez
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }
        
        // Glow sprite (internal - sadece cache için)
        Sprite CreateGlowSpriteInternal()
        {
            int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            
            Vector2 center = new Vector2(size / 2f, size / 2f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), center) / (size / 2f);
                    float alpha = Mathf.Clamp01(1f - dist * dist);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }
        
        // Ring sprite (internal - sadece cache için)
        Sprite CreateRingSpriteInternal()
        {
            int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            
            Vector2 center = new Vector2(size / 2f, size / 2f);
            float innerRadius = 0.7f;
            float outerRadius = 1f;
            
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), center) / (size / 2f);
                    float alpha = 0f;
                    if (dist > innerRadius && dist < outerRadius)
                    {
                        float ringPos = (dist - innerRadius) / (outerRadius - innerRadius);
                        alpha = Mathf.Sin(ringPos * Mathf.PI);
                    }
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }
        
        // Sparkle/Star sprite
        Sprite CreateSparkleSprite()
        {
            int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            
            // Temizle
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    tex.SetPixel(x, y, Color.clear);
            
            Vector2 center = new Vector2(size / 2f, size / 2f);
            
            // 4 yönlü star
            for (int i = 0; i < size; i++)
            {
                float t = Mathf.Abs(i - size / 2f) / (size / 2f);
                float alpha = Mathf.Pow(1f - t, 2f);
                
                // Yatay ve dikey çizgiler
                tex.SetPixel(i, size / 2, new Color(1f, 1f, 1f, alpha));
                tex.SetPixel(size / 2, i, new Color(1f, 1f, 1f, alpha));
            }
            
            // Merkez glow
            for (int y = size/2-3; y <= size/2+3; y++)
                for (int x = size/2-3; x <= size/2+3; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), center) / 3f;
                    float alpha = Mathf.Clamp01(1f - dist);
                    var existing = tex.GetPixel(x, y);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Max(existing.a, alpha)));
                }
            
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }
        
        // PowerUp oluşturulduğunda shimmer efektini başlat
        // NOT: Artık CheckPowerUpParticles() Update'de otomatik kontrol ediyor
        void StartPowerUpParticles(Vector2Int pos, PowerUpType type)
        {
            // Boş - otomatik sistem kullanılıyor
        }
        #endregion

        #region GUI
        void OnGUI()
        {
            // Her zaman görünen basit test
            GUI.color = Color.white;
            GUI.backgroundColor = Color.black;
            
            if (!showDebug) return;
            
            // Panel arka planı
            GUI.Box(new Rect(5, 5, 210, 430), "");
            float y = 12;
            GUI.Label(new Rect(12, y, 180, 20), $"<b>Match-3 V8</b>"); y += 18;
            GUI.Label(new Rect(12, y, 180, 18), $"Score:{score} Combo:{combo}"); y += 16;
            GUI.Label(new Rect(12, y, 180, 18), $"Busy:{busy}"); y += 20;

            if (GUI.Button(new Rect(12, y, 55, 22), "New")) NewGame();
            if (GUI.Button(new Rect(72, y, 55, 22), "Fix")) { for (int xx = 0; xx < width; xx++) for (int yy = 0; yy < height; yy++) if (grid[xx, yy].view) grid[xx, yy].view.transform.position = GridToWorld(xx, yy); }
            if (GUI.Button(new Rect(132, y, 55, 22), "Shuf")) Shuffle();
            y += 28;

            GUI.Label(new Rect(12, y, 180, 16), "--- Power-Ups ---"); y += 16;
            if (GUI.Button(new Rect(12, y, 35, 20), "RH")) SpawnPU(PowerUpType.RocketH);
            if (GUI.Button(new Rect(50, y, 35, 20), "RV")) SpawnPU(PowerUpType.RocketV);
            if (GUI.Button(new Rect(88, y, 35, 20), "P")) SpawnPU(PowerUpType.Propeller);
            if (GUI.Button(new Rect(126, y, 35, 20), "B")) SpawnPU(PowerUpType.Bomb);
            if (GUI.Button(new Rect(164, y, 35, 20), "LB")) SpawnPU(PowerUpType.LightBall);
            y += 26;

            GUI.Label(new Rect(12, y, 180, 16), "--- Combos ---"); y += 16;
            if (GUI.Button(new Rect(12, y, 55, 20), "R+R")) SpawnCombo(PowerUpType.RocketH, PowerUpType.RocketV);
            if (GUI.Button(new Rect(72, y, 55, 20), "R+B")) SpawnCombo(PowerUpType.RocketH, PowerUpType.Bomb);
            if (GUI.Button(new Rect(132, y, 55, 20), "B+B")) SpawnCombo(PowerUpType.Bomb, PowerUpType.Bomb);
            y += 22;
            if (GUI.Button(new Rect(12, y, 55, 20), "LB+R")) SpawnCombo(PowerUpType.LightBall, PowerUpType.RocketH);
            if (GUI.Button(new Rect(72, y, 55, 20), "LB+B")) SpawnCombo(PowerUpType.LightBall, PowerUpType.Bomb);
            if (GUI.Button(new Rect(132, y, 55, 20), "LB+LB")) SpawnCombo(PowerUpType.LightBall, PowerUpType.LightBall);
            y += 22;
            if (GUI.Button(new Rect(12, y, 55, 20), "P+P")) SpawnCombo(PowerUpType.Propeller, PowerUpType.Propeller);
            if (GUI.Button(new Rect(72, y, 55, 20), "P+R")) SpawnCombo(PowerUpType.Propeller, PowerUpType.RocketH);
            if (GUI.Button(new Rect(132, y, 55, 20), "P+B")) SpawnCombo(PowerUpType.Propeller, PowerUpType.Bomb);
            y += 28;

            GUI.Label(new Rect(12, y, 180, 16), "--- Log ---"); y += 14;
            var st = new GUIStyle(GUI.skin.label) { fontSize = 9 };
            foreach (var l in logs.Take(8)) { GUI.Label(new Rect(12, y, 180, 13), l, st); y += 11; }
        }

        void SpawnPU(PowerUpType t)
        {
            for (int i = 0; i < 50; i++)
            {
                int x = Random.Range(0, width), yy = Random.Range(0, height);
                if (!grid[x, yy].IsEmpty && !grid[x, yy].HasPowerUp)
                {
                    grid[x, yy].powerUp = t;
                    if (t == PowerUpType.LightBall) grid[x, yy].type = -1;
                    SetPUSprite(new Vector2Int(x, yy), t);
                    Log($"Spawn {t}");
                    return;
                }
            }
        }
        
        void SpawnCombo(PowerUpType t1, PowerUpType t2)
        {
            for (int yy = 0; yy < height; yy++)
            {
                for (int x = 0; x < width - 1; x++)
                {
                    if (!grid[x, yy].IsEmpty && !grid[x, yy].HasPowerUp &&
                        !grid[x + 1, yy].IsEmpty && !grid[x + 1, yy].HasPowerUp)
                    {
                        grid[x, yy].powerUp = t1;
                        grid[x + 1, yy].powerUp = t2;
                        if (t1 == PowerUpType.LightBall) grid[x, yy].type = -1;
                        if (t2 == PowerUpType.LightBall) grid[x + 1, yy].type = -1;
                        SetPUSprite(new Vector2Int(x, yy), t1);
                        SetPUSprite(new Vector2Int(x + 1, yy), t2);
                        Log($"Combo {t1}+{t2}");
                        return;
                    }
                }
            }
        }
        
        void Shuffle()
        {
            var pieces = new List<(int type, PowerUpType pu)>();
            for (int x = 0; x < width; x++)
                for (int y = 0; y < height; y++)
                    if (!grid[x, y].IsEmpty)
                        pieces.Add((grid[x, y].type, grid[x, y].powerUp));
            
            // Fisher-Yates shuffle
            for (int i = pieces.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (pieces[i], pieces[j]) = (pieces[j], pieces[i]);
            }
            
            int idx = 0;
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    if (!grid[x, y].IsEmpty && idx < pieces.Count)
                    {
                        grid[x, y].type = pieces[idx].type;
                        grid[x, y].powerUp = pieces[idx].pu;
                        if (pieces[idx].pu != PowerUpType.None)
                            SetPUSprite(new Vector2Int(x, y), pieces[idx].pu);
                        else if (pieces[idx].type >= 0 && pieces[idx].type < pieceTypes.Length)
                            grid[x, y].view?.SetPieceType(pieceTypes[pieces[idx].type]);
                        idx++;
                    }
                }
            }
            Log("Shuffled");
        }
        #endregion

        public int Width => width;
        public int Height => height;
    }
}