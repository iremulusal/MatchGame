using UnityEngine;
using System.Collections.Generic;

namespace Match3.Core
{
    /// <summary>
    /// Generic Object Pool - GC allocation'ı minimize eder
    /// Piece'ler sürekli yaratılıp yok edilmez, recycle edilir
    /// </summary>
    public class PiecePool : MonoBehaviour
    {
        [Header("Pool Settings")]
        [SerializeField] private PieceView piecePrefab;
        [SerializeField] private int initialPoolSize = 100;
        [SerializeField] private int maxPoolSize = 200;
        [SerializeField] private Transform poolContainer;

        // Pool storage - Dictionary for type-based pooling
        private Queue<PieceView> availablePieces;
        private List<PieceView> allPieces;

        // Stats for debugging
        private int totalCreated;
        private int currentActive;

        #region Initialization

        private void Awake()
        {
            availablePieces = new Queue<PieceView>(initialPoolSize);
            allPieces = new List<PieceView>(maxPoolSize);

            if (poolContainer == null)
            {
                GameObject container = new GameObject("_PiecePool");
                container.transform.SetParent(transform);
                poolContainer = container.transform;
            }

            PrewarmPool();
        }

        /// <summary>
        /// Başlangıçta pool'u doldurur - oyun başladığında allocation olmaz
        /// </summary>
        private void PrewarmPool()
        {
            for (int i = 0; i < initialPoolSize; i++)
            {
                PieceView piece = CreateNewPiece();
                piece.gameObject.SetActive(false);
                availablePieces.Enqueue(piece);
            }

            Debug.Log($"[PiecePool] Prewarmed with {initialPoolSize} pieces");
        }

        private PieceView CreateNewPiece()
        {
            PieceView piece = Instantiate(piecePrefab, poolContainer);
            piece.gameObject.SetActive(false);
            allPieces.Add(piece);
            totalCreated++;
            return piece;
        }

        #endregion

        #region Public API

        /// <summary>
        /// Pool'dan piece al
        /// </summary>
        public PieceView Get(PieceData data, Vector3 position, Transform parent)
        {
            PieceView piece;

            if (availablePieces.Count > 0)
            {
                piece = availablePieces.Dequeue();
            }
            else if (totalCreated < maxPoolSize)
            {
                piece = CreateNewPiece();
                Debug.LogWarning($"[PiecePool] Pool exhausted, creating new piece ({totalCreated}/{maxPoolSize})");
            }
            else
            {
                Debug.LogError("[PiecePool] Max pool size reached!");
                return null;
            }

            // Setup piece
            piece.transform.SetParent(parent);
            piece.transform.position = position;
            piece.transform.localScale = Vector3.one;
            piece.SetPieceType(data);
            piece.gameObject.SetActive(true);

            currentActive++;
            return piece;
        }

        /// <summary>
        /// Piece'i pool'a geri döndür
        /// </summary>
        public void Return(PieceView piece)
        {
            if (piece == null) return;

            piece.OnDespawn();
            piece.transform.SetParent(poolContainer);
            piece.gameObject.SetActive(false);

            availablePieces.Enqueue(piece);
            currentActive--;
        }

        /// <summary>
        /// Tüm aktif piece'leri pool'a döndür
        /// </summary>
        public void ReturnAll()
        {
            foreach (var piece in allPieces)
            {
                if (piece.gameObject.activeSelf)
                {
                    Return(piece);
                }
            }
        }

        /// <summary>
        /// Pool'u tamamen temizle
        /// </summary>
        public void Clear()
        {
            foreach (var piece in allPieces)
            {
                if (piece != null)
                {
                    Destroy(piece.gameObject);
                }
            }

            allPieces.Clear();
            availablePieces.Clear();
            totalCreated = 0;
            currentActive = 0;
        }

        #endregion

        #region Debug

        public int TotalCreated => totalCreated;
        public int CurrentActive => currentActive;
        public int Available => availablePieces.Count;

        private void OnGUI()
        {
#if UNITY_EDITOR
            if (Debug.isDebugBuild)
            {
                GUI.Label(new Rect(10, 10, 300, 60),
                    $"Pool: {currentActive} active / {availablePieces.Count} available / {totalCreated} total");
            }
#endif
        }

        #endregion
    }
}
