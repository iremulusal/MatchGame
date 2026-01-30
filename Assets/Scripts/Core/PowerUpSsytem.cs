using UnityEngine;
using System.Collections.Generic;

namespace Match3.Core
{
    /// <summary>
    /// Royal Match tarzı Power-Up sistemi
    /// Memory-efficient: Object pooling, pre-allocated collections
    /// Performance: O(n) pattern detection, batched effects
    /// </summary>
    public class PowerUpSystem : MonoBehaviour
    {
        #region Enums
        public enum PowerUpType
        {
            None = 0,
            Rocket_Horizontal = 1,  // 4'lü yatay eşleşme
            Rocket_Vertical = 2,    // 4'lü dikey eşleşme
            Propeller = 3,          // 2x2 kare eşleşme
            TNT = 4,                // L veya T şekli (5'li)
            DiscoBall = 5           // 5'li düz çizgi
        }
        #endregion

        #region Serialized Fields
        [Header("Power-Up Sprites")]
        [SerializeField] private Sprite rocketHorizontalSprite;
        [SerializeField] private Sprite rocketVerticalSprite;
        [SerializeField] private Sprite propellerSprite;
        [SerializeField] private Sprite tntSprite;
        [SerializeField] private Sprite discoBallSprite;

        [Header("Color-specific Power-Up Sprites")]
        [SerializeField] private PowerUpSpriteSet[] colorPowerUpSprites;

        [Header("Effect Settings")]
        [SerializeField] private float rocketSpeed = 20f;
        [SerializeField] private float tntRadius = 2f;
        [SerializeField] private float propellerDuration = 0.5f;
        [SerializeField] private float chainReactionDelay = 0.1f;
        #endregion

        #region Data Structures
        [System.Serializable]
        public struct PowerUpSpriteSet
        {
            public Sprite rocket;
            public Sprite propeller;
            public Sprite tnt;
            public Sprite discoBall;
        }

        public struct MatchPattern
        {
            public PowerUpType powerUpType;
            public Vector2Int powerUpPosition;
            public List<Vector2Int> matchedCells;
            public int colorIndex;
        }

        public struct PowerUpEffect
        {
            public PowerUpType type;
            public Vector2Int position;
            public int colorIndex;
            public List<Vector2Int> affectedCells;
        }
        #endregion

        #region Pre-allocated Collections
        // GC-free collections
        private readonly List<Vector2Int> tempCells = new List<Vector2Int>(16);
        private readonly List<Vector2Int> horizontalLine = new List<Vector2Int>(8);
        private readonly List<Vector2Int> verticalLine = new List<Vector2Int>(8);
        private readonly HashSet<Vector2Int> visitedCells = new HashSet<Vector2Int>();
        private readonly List<PowerUpEffect> pendingEffects = new List<PowerUpEffect>(8);
        private readonly Queue<PowerUpEffect> effectQueue = new Queue<PowerUpEffect>(16);
        #endregion

        #region Pattern Detection - O(n) Algorithm

        /// <summary>
        /// Verilen eşleşme listesinden en uygun power-up pattern'ini tespit eder
        /// Royal Match kuralları:
        /// - 5'li düz çizgi → Disco Ball (Light Ball)
        /// - L veya T şekli (5+) → TNT
        /// - 2x2 kare → Propeller
        /// - 4'lü yatay → Horizontal Rocket
        /// - 4'lü dikey → Vertical Rocket
        /// </summary>
        public MatchPattern DetectPattern(List<Vector2Int> matchedCells, int[,] grid, int width, int height)
        {
            MatchPattern result = new MatchPattern
            {
                powerUpType = PowerUpType.None,
                matchedCells = matchedCells,
                powerUpPosition = matchedCells.Count > 0 ? matchedCells[0] : Vector2Int.zero
            };

            if (matchedCells.Count < 4) return result;

            // Renk index'ini al (ilk hücreden)
            if (matchedCells.Count > 0)
            {
                var pos = matchedCells[0];
                result.colorIndex = grid[pos.x, pos.y];
            }

            // Priority sırasına göre kontrol:
            // 1. Disco Ball (5 düz çizgi) - En yüksek öncelik
            if (TryDetectDiscoBall(matchedCells, out Vector2Int discoBallPos))
            {
                result.powerUpType = PowerUpType.DiscoBall;
                result.powerUpPosition = discoBallPos;
                return result;
            }

            // 2. TNT (L veya T şekli)
            if (TryDetectTNT(matchedCells, grid, width, height, out Vector2Int tntPos))
            {
                result.powerUpType = PowerUpType.TNT;
                result.powerUpPosition = tntPos;
                return result;
            }

            // 3. Propeller (2x2 kare)
            if (TryDetectPropeller(matchedCells, grid, width, height, out Vector2Int propellerPos))
            {
                result.powerUpType = PowerUpType.Propeller;
                result.powerUpPosition = propellerPos;
                return result;
            }

            // 4. Rocket (4'lü çizgi)
            if (TryDetectRocket(matchedCells, out Vector2Int rocketPos, out bool isHorizontal))
            {
                result.powerUpType = isHorizontal ? PowerUpType.Rocket_Horizontal : PowerUpType.Rocket_Vertical;
                result.powerUpPosition = rocketPos;
                return result;
            }

            return result;
        }

        /// <summary>
        /// 5'li düz çizgi tespiti → Disco Ball
        /// </summary>
        private bool TryDetectDiscoBall(List<Vector2Int> cells, out Vector2Int position)
        {
            position = Vector2Int.zero;

            // Yatay 5'li kontrol
            horizontalLine.Clear();
            foreach (var cell in cells)
            {
                horizontalLine.Clear();
                horizontalLine.Add(cell);

                // Sola git
                for (int x = cell.x - 1; x >= 0; x--)
                {
                    var checkPos = new Vector2Int(x, cell.y);
                    if (cells.Contains(checkPos))
                        horizontalLine.Add(checkPos);
                    else
                        break;
                }

                // Sağa git
                for (int x = cell.x + 1; x < 100; x++)
                {
                    var checkPos = new Vector2Int(x, cell.y);
                    if (cells.Contains(checkPos))
                        horizontalLine.Add(checkPos);
                    else
                        break;
                }

                if (horizontalLine.Count >= 5)
                {
                    // Orta pozisyon
                    position = cell;
                    return true;
                }
            }

            // Dikey 5'li kontrol
            foreach (var cell in cells)
            {
                verticalLine.Clear();
                verticalLine.Add(cell);

                // Aşağı git
                for (int y = cell.y - 1; y >= 0; y--)
                {
                    var checkPos = new Vector2Int(cell.x, y);
                    if (cells.Contains(checkPos))
                        verticalLine.Add(checkPos);
                    else
                        break;
                }

                // Yukarı git
                for (int y = cell.y + 1; y < 100; y++)
                {
                    var checkPos = new Vector2Int(cell.x, y);
                    if (cells.Contains(checkPos))
                        verticalLine.Add(checkPos);
                    else
                        break;
                }

                if (verticalLine.Count >= 5)
                {
                    position = cell;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// L veya T şekli tespiti → TNT
        /// En az 5 hücre ve hem yatay hem dikey bağlantı olmalı
        /// </summary>
        private bool TryDetectTNT(List<Vector2Int> cells, int[,] grid, int width, int height, out Vector2Int position)
        {
            position = Vector2Int.zero;

            if (cells.Count < 5) return false;

            // Her hücreyi potansiyel köşe noktası olarak kontrol et
            foreach (var cell in cells)
            {
                int horizontalCount = 1;
                int verticalCount = 1;

                // Yatay sayım
                for (int x = cell.x - 1; x >= 0 && cells.Contains(new Vector2Int(x, cell.y)); x--)
                    horizontalCount++;
                for (int x = cell.x + 1; x < width && cells.Contains(new Vector2Int(x, cell.y)); x++)
                    horizontalCount++;

                // Dikey sayım
                for (int y = cell.y - 1; y >= 0 && cells.Contains(new Vector2Int(cell.x, y)); y--)
                    verticalCount++;
                for (int y = cell.y + 1; y < height && cells.Contains(new Vector2Int(cell.x, y)); y++)
                    verticalCount++;

                // L şekli: 3+ yatay VE 3+ dikey (kesişim noktasında)
                // T şekli: 3+ bir yönde VE 2+ diğer yönde
                if ((horizontalCount >= 3 && verticalCount >= 2) || 
                    (horizontalCount >= 2 && verticalCount >= 3))
                {
                    position = cell; // Kesişim noktası
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 2x2 kare tespiti → Propeller
        /// </summary>
        private bool TryDetectPropeller(List<Vector2Int> cells, int[,] grid, int width, int height, out Vector2Int position)
        {
            position = Vector2Int.zero;

            foreach (var cell in cells)
            {
                // cell'i sol-alt köşe olarak kabul et ve 2x2 kontrol
                bool hasRight = cells.Contains(new Vector2Int(cell.x + 1, cell.y));
                bool hasUp = cells.Contains(new Vector2Int(cell.x, cell.y + 1));
                bool hasUpRight = cells.Contains(new Vector2Int(cell.x + 1, cell.y + 1));

                if (hasRight && hasUp && hasUpRight)
                {
                    // 2x2'nin merkezi
                    position = cell;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 4'lü çizgi tespiti → Rocket
        /// </summary>
        private bool TryDetectRocket(List<Vector2Int> cells, out Vector2Int position, out bool isHorizontal)
        {
            position = Vector2Int.zero;
            isHorizontal = true;

            if (cells.Count < 4) return false;

            // Yatay 4'lü kontrol
            foreach (var cell in cells)
            {
                horizontalLine.Clear();
                horizontalLine.Add(cell);

                for (int x = cell.x - 1; x >= 0; x--)
                {
                    var checkPos = new Vector2Int(x, cell.y);
                    if (cells.Contains(checkPos))
                        horizontalLine.Add(checkPos);
                    else
                        break;
                }

                for (int x = cell.x + 1; x < 100; x++)
                {
                    var checkPos = new Vector2Int(x, cell.y);
                    if (cells.Contains(checkPos))
                        horizontalLine.Add(checkPos);
                    else
                        break;
                }

                if (horizontalLine.Count >= 4)
                {
                    // 4'lü ama 5'li değil (5'li disco ball olur)
                    if (horizontalLine.Count == 4)
                    {
                        position = cell;
                        isHorizontal = true;
                        return true;
                    }
                }
            }

            // Dikey 4'lü kontrol
            foreach (var cell in cells)
            {
                verticalLine.Clear();
                verticalLine.Add(cell);

                for (int y = cell.y - 1; y >= 0; y--)
                {
                    var checkPos = new Vector2Int(cell.x, y);
                    if (cells.Contains(checkPos))
                        verticalLine.Add(checkPos);
                    else
                        break;
                }

                for (int y = cell.y + 1; y < 100; y++)
                {
                    var checkPos = new Vector2Int(cell.x, y);
                    if (cells.Contains(checkPos))
                        verticalLine.Add(checkPos);
                    else
                        break;
                }

                if (verticalLine.Count >= 4 && verticalLine.Count < 5)
                {
                    position = cell;
                    isHorizontal = false;
                    return true;
                }
            }

            return false;
        }

        #endregion

        #region Power-Up Effects

        /// <summary>
        /// Power-up efektini hesaplar - etkilenen hücreleri döndürür
        /// </summary>
        public List<Vector2Int> CalculateEffect(PowerUpType type, Vector2Int position, int width, int height, int[,] grid)
        {
            tempCells.Clear();

            switch (type)
            {
                case PowerUpType.Rocket_Horizontal:
                    // Tüm satırı temizle
                    for (int x = 0; x < width; x++)
                        tempCells.Add(new Vector2Int(x, position.y));
                    break;

                case PowerUpType.Rocket_Vertical:
                    // Tüm sütunu temizle
                    for (int y = 0; y < height; y++)
                        tempCells.Add(new Vector2Int(position.x, y));
                    break;

                case PowerUpType.Propeller:
                    // Rastgele hedef + komşular
                    tempCells.Add(position);
                    AddNeighbors(position, width, height);
                    break;

                case PowerUpType.TNT:
                    // 2 tile yarıçapında patlama (5x5 alan)
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        for (int dy = -2; dy <= 2; dy++)
                        {
                            int x = position.x + dx;
                            int y = position.y + dy;
                            if (x >= 0 && x < width && y >= 0 && y < height)
                                tempCells.Add(new Vector2Int(x, y));
                        }
                    }
                    break;

                case PowerUpType.DiscoBall:
                    // Belirli renkteki tüm taşları temizle
                    // Bu dışarıdan renk bilgisi ile çağrılmalı
                    break;
            }

            return new List<Vector2Int>(tempCells);
        }

        /// <summary>
        /// Disco Ball efekti - belirli renkteki tüm taşları bul
        /// </summary>
        public List<Vector2Int> CalculateDiscoBallEffect(int targetColor, int width, int height, int[,] grid)
        {
            tempCells.Clear();

            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    if (grid[x, y] == targetColor)
                        tempCells.Add(new Vector2Int(x, y));
                }
            }

            return new List<Vector2Int>(tempCells);
        }

        private void AddNeighbors(Vector2Int pos, int width, int height)
        {
            // 4 yönlü komşular
            if (pos.x > 0) tempCells.Add(new Vector2Int(pos.x - 1, pos.y));
            if (pos.x < width - 1) tempCells.Add(new Vector2Int(pos.x + 1, pos.y));
            if (pos.y > 0) tempCells.Add(new Vector2Int(pos.x, pos.y - 1));
            if (pos.y < height - 1) tempCells.Add(new Vector2Int(pos.x, pos.y + 1));
        }

        #endregion

        #region Power-Up Combinations

        /// <summary>
        /// İki power-up kombinasyonu efekti
        /// Royal Match kurallarına göre:
        /// - Rocket + Rocket = Satır + Sütun
        /// - Rocket + TNT = 3 satır + 3 sütun
        /// - TNT + TNT = 4 tile yarıçapı
        /// - Propeller + Rocket/TNT = Taşı rastgele hedefe taşı
        /// - DiscoBall + Any = En yaygın rengi power-up'a çevir
        /// - DiscoBall + DiscoBall = Tüm tahtayı temizle
        /// </summary>
        public List<Vector2Int> CalculateCombinationEffect(
            PowerUpType type1, PowerUpType type2, 
            Vector2Int position, int width, int height, int[,] grid)
        {
            tempCells.Clear();

            // Sıralama (küçük önce)
            if ((int)type1 > (int)type2)
            {
                var temp = type1;
                type1 = type2;
                type2 = temp;
            }

            // Rocket + Rocket
            if (type1 == PowerUpType.Rocket_Horizontal || type1 == PowerUpType.Rocket_Vertical)
            {
                if (type2 == PowerUpType.Rocket_Horizontal || type2 == PowerUpType.Rocket_Vertical)
                {
                    // Hem satır hem sütun
                    for (int x = 0; x < width; x++)
                        tempCells.Add(new Vector2Int(x, position.y));
                    for (int y = 0; y < height; y++)
                    {
                        var cell = new Vector2Int(position.x, y);
                        if (!tempCells.Contains(cell))
                            tempCells.Add(cell);
                    }
                    return new List<Vector2Int>(tempCells);
                }
            }

            // Rocket + TNT = 3 satır + 3 sütun
            if ((type1 == PowerUpType.Rocket_Horizontal || type1 == PowerUpType.Rocket_Vertical) 
                && type2 == PowerUpType.TNT)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    int y = position.y + dy;
                    if (y >= 0 && y < height)
                    {
                        for (int x = 0; x < width; x++)
                            tempCells.Add(new Vector2Int(x, y));
                    }
                }
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = position.x + dx;
                    if (x >= 0 && x < width)
                    {
                        for (int y = 0; y < height; y++)
                        {
                            var cell = new Vector2Int(x, y);
                            if (!tempCells.Contains(cell))
                                tempCells.Add(cell);
                        }
                    }
                }
                return new List<Vector2Int>(tempCells);
            }

            // TNT + TNT = 4 tile yarıçapı (9x9 alan)
            if (type1 == PowerUpType.TNT && type2 == PowerUpType.TNT)
            {
                for (int dx = -4; dx <= 4; dx++)
                {
                    for (int dy = -4; dy <= 4; dy++)
                    {
                        int x = position.x + dx;
                        int y = position.y + dy;
                        if (x >= 0 && x < width && y >= 0 && y < height)
                            tempCells.Add(new Vector2Int(x, y));
                    }
                }
                return new List<Vector2Int>(tempCells);
            }

            // DiscoBall + DiscoBall = Tüm tahta
            if (type1 == PowerUpType.DiscoBall && type2 == PowerUpType.DiscoBall)
            {
                for (int x = 0; x < width; x++)
                {
                    for (int y = 0; y < height; y++)
                    {
                        tempCells.Add(new Vector2Int(x, y));
                    }
                }
                return new List<Vector2Int>(tempCells);
            }

            // Propeller + Propeller = 3 rastgele hedef
            if (type1 == PowerUpType.Propeller && type2 == PowerUpType.Propeller)
            {
                // Bu özel olarak handle edilmeli - 3 propeller oluştur
                tempCells.Add(position);
                return new List<Vector2Int>(tempCells);
            }

            // Varsayılan: tek power-up efekti
            return CalculateEffect(type1, position, width, height, grid);
        }

        #endregion

        #region Sprite Getters

        public Sprite GetPowerUpSprite(PowerUpType type, int colorIndex = -1)
        {
            // Renk-spesifik sprite varsa onu kullan
            if (colorIndex >= 0 && colorIndex < colorPowerUpSprites.Length)
            {
                var colorSet = colorPowerUpSprites[colorIndex];
                switch (type)
                {
                    case PowerUpType.Rocket_Horizontal:
                    case PowerUpType.Rocket_Vertical:
                        if (colorSet.rocket != null) return colorSet.rocket;
                        break;
                    case PowerUpType.Propeller:
                        if (colorSet.propeller != null) return colorSet.propeller;
                        break;
                    case PowerUpType.TNT:
                        if (colorSet.tnt != null) return colorSet.tnt;
                        break;
                    case PowerUpType.DiscoBall:
                        if (colorSet.discoBall != null) return colorSet.discoBall;
                        break;
                }
            }

            // Varsayılan sprite
            switch (type)
            {
                case PowerUpType.Rocket_Horizontal:
                    return rocketHorizontalSprite;
                case PowerUpType.Rocket_Vertical:
                    return rocketVerticalSprite;
                case PowerUpType.Propeller:
                    return propellerSprite;
                case PowerUpType.TNT:
                    return tntSprite;
                case PowerUpType.DiscoBall:
                    return discoBallSprite;
                default:
                    return null;
            }
        }

        #endregion
    }
}