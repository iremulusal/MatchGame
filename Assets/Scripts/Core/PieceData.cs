using UnityEngine;

namespace Match3.Core
{
    /// <summary>
    /// Piece type tanımı - ScriptableObject ile data-driven design
    /// Inspector'da kolayca yeni piece türleri eklenebilir
    /// </summary>
    [CreateAssetMenu(fileName = "PieceData", menuName = "Match3/Piece Data")]
    public class PieceData : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] private string pieceName;
        [SerializeField] private int typeIndex;

        [Header("Visuals")]
        [SerializeField] private Sprite sprite;
        [SerializeField] private Color color = Color.white;
        [SerializeField] private GameObject prefab;

        [Header("Effects")]
        [SerializeField] private ParticleSystem matchEffect;
        [SerializeField] private AudioClip matchSound;

        [Header("Scoring")]
        [SerializeField] private int baseScore = 10;
        [SerializeField] private int bonusScore = 5;

        // Properties
        public string PieceName => pieceName;
        public int TypeIndex => typeIndex;
        public Sprite Sprite => sprite;
        public Color Color => color;
        public GameObject Prefab => prefab;
        public ParticleSystem MatchEffect => matchEffect;
        public AudioClip MatchSound => matchSound;
        public int BaseScore => baseScore;
        public int BonusScore => bonusScore;

        private void OnValidate()
        {
            if (string.IsNullOrEmpty(pieceName))
            {
                pieceName = name;
            }
        }
    }
}
