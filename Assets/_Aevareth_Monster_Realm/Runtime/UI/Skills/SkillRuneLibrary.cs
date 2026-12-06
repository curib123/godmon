using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Aevareth.UI
{
    /// <summary>Sprite-only training lookup. Does not load battle prefabs or their sound dependencies.</summary>
    public sealed class SkillRuneLibrary : ScriptableObject
    {
        [SerializeField] private string[] _ids = Array.Empty<string>();
        [SerializeField] private Sprite[] _sprites = Array.Empty<Sprite>();

        public Sprite Find(string skillId)
        {
            for (int i = 0; i < _ids.Length && i < _sprites.Length; i++)
                if (string.Equals(_ids[i], skillId, StringComparison.Ordinal)) return _sprites[i];
            return null;
        }

        public void Configure(BattleSkillPresentation[] presentations, bool preserveOtherRunes = false)
        {
            if (presentations == null) throw new ArgumentNullException(nameof(presentations));
            if (presentations.Any(presentation => presentation == null || presentation.Artwork == null))
                throw new ArgumentException("Every skill needs a rune sprite.", nameof(presentations));
            var runes = new Dictionary<string, Sprite>(StringComparer.Ordinal);
            if (preserveOtherRunes)
                for (int i = 0; i < _ids.Length && i < _sprites.Length; i++)
                    runes.TryAdd(_ids[i], _sprites[i]);
            foreach (var presentation in presentations)
                runes[presentation.SkillId] = presentation.Artwork;
            _ids = runes.Keys.ToArray();
            _sprites = runes.Values.ToArray();
        }
    }
}
