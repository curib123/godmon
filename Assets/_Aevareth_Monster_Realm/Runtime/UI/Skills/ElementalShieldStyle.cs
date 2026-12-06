using Aevareth.Adventure;
using UnityEngine;

namespace Aevareth.UI
{
    /// <summary>Artwork and orbit tuning for an elemental shield.</summary>
    public sealed class ElementalShieldStyle : ScriptableObject
    {
        public MapElement Element;
        public Texture2D Master;
        [Tooltip("The master artwork's Sprite subasset used beside the active fighter's HP panel.")]
        public Sprite IndicatorSprite;
        [Range(1.2f, 8f)] public float Period = 3.60f;
        [Range(.12f, .7f)] public float GatherSeconds = .32f;
        [Range(.2f, .65f)] public float ExpireSeconds = .38f;
        [Range(0f, 1f)] public float Recoil = .55f;
        [Range(-1, 1)] public int SpinDirection = 1;
        [Range(3, 4)] public int OrbitFaces = 3;
        public int FaceCount => Mathf.Clamp(OrbitFaces, 3, 4);
    }
}
