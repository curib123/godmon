#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Aevareth.Adventure
{
    /// <summary>One authored prototype definition as stored in <c>skill-prototypes.json</c>.</summary>
    [Serializable]
    public sealed class SkillPrototypeRecord
    {
        public string id, name, element, category, readiness, status, behavior, applies, exploits, delivery, deliveryMethod, ultimateOf;
        public int wave, power, uses, unlockLevel, statusTurns;
        public int supportOffencePercent, supportDefencePercent, supportCriticalPoints, shieldHpPercent;
        public int applicationChancePercent = 100;
        public int hits = 1, pierce, shieldPierce, lifesteal, critBonus, finisherThreshold, finisherBonus, conditionTurns, conditionHits, exploitBonus, selfHeal, reflect, disrupt;
        public bool breakShield, consumes, consumesPoison, cleanseSelf;
        public string combos, counterplay, animation, camera, sfx, placeholder;
    }

    /// <summary>A validated prototype: its design record and the battle rules built from it.</summary>
    public sealed class SkillPrototype
    {
        public SkillPrototypeRecord Record { get; }
        public BattleSkill Skill { get; }
        public SkillReadiness Readiness { get; }
        internal SkillPrototype(SkillPrototypeRecord record, BattleSkill skill, SkillReadiness readiness)
        { Record = record; Skill = skill; Readiness = readiness; }
    }

    /// <summary>
    /// The developer-only catalog of prototype skills. It exists only in the Editor, is never registered in
    /// <see cref="BattleSkills"/>, never appears in a learnset or save, and is fought only through <see cref="BattleLab"/>.
    /// A prototype is promoted by adding its finished assets and a production definition, never by reading this file.
    /// </summary>
    public static class SkillPrototypeCatalog
    {
        public const string RelativePath = "_Aevareth_Monster_Realm/Data/Adventure/Skills/Prototypes/skill-prototypes.json";
        public const string IdPrefix = "proto-";

        [Serializable]
        private sealed class Document
        {
            public string system;
            public int version;
            public SkillPrototypeRecord[] skills;
        }

        public static IReadOnlyList<SkillPrototype> Load() => Parse(File.ReadAllText(Path.Combine(Application.dataPath, RelativePath)));

        public static IReadOnlyList<SkillPrototype> Parse(string json)
        {
            var document = JsonUtility.FromJson<Document>(json);
            if (document == null || document.system != "AevarethSkillPrototypes" || document.version != 1 || document.skills == null)
                throw new InvalidDataException("Unknown skill prototype document.");
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.Ordinal);
            var ultimateOriginals = new HashSet<string>(StringComparer.Ordinal);
            var result = new List<SkillPrototype>(document.skills.Length);
            foreach (var record in document.skills)
            {
                if (record == null) throw new InvalidDataException("A prototype entry is empty.");
                string where = record.id ?? "<missing id>";
                if (string.IsNullOrWhiteSpace(record.id) || !record.id.StartsWith(IdPrefix, StringComparison.Ordinal) || record.id.Length > 64)
                    throw new InvalidDataException(where + ": prototype ids start with '" + IdPrefix + "'.");
                if (!ids.Add(record.id) || string.IsNullOrWhiteSpace(record.name) || !names.Add(record.name))
                    throw new InvalidDataException(where + ": ids and names must be unique.");
                if (BattleSkills.Find(record.id) != null) throw new InvalidDataException(where + ": collides with a production skill.");
                if (!string.IsNullOrEmpty(record.ultimateOf) && !ultimateOriginals.Add(record.ultimateOf))
                    throw new InvalidDataException(where + ": a skill can have only one Ultimate counterpart.");
                var readiness = Parse<SkillReadiness>(record.readiness, where);
                if (readiness == SkillReadiness.ProductionReady)
                    throw new InvalidDataException(where + ": a production-ready skill belongs in the production catalog, not here.");
                foreach (string text in new[] { record.combos, record.counterplay, record.animation, record.camera, record.sfx, record.placeholder })
                    if (string.IsNullOrWhiteSpace(text)) throw new InvalidDataException(where + ": every design specification is required.");
                if (record.unlockLevel < 1 || record.unlockLevel > MonsterGrowth.MaxLevel || record.unlockLevel > 1 && record.unlockLevel % 5 != 0)
                    throw new InvalidDataException(where + ": unlocks follow the level-1 and every-five-levels rhythm.");
                result.Add(new SkillPrototype(record, Build(record, where), readiness));
            }
            return result.AsReadOnly();
        }

        private static BattleSkill Build(SkillPrototypeRecord r, string where)
        {
            var kind = Parse<SkillKind>(r.category, where);
            var element = Parse<MapElement>(r.element, where);
            var status = Parse<StatusKind>(r.status, where);
            var behavior = Parse<SkillBehavior>(r.behavior, where);
            var applies = Parse<ElementalCondition>(r.applies, where);
            var exploits = Parse<ElementalCondition>(r.exploits, where);
            var delivery = string.IsNullOrEmpty(r.delivery) ? SkillDelivery.Standard : Parse<SkillDelivery>(r.delivery, where);
            var method = string.IsNullOrEmpty(r.deliveryMethod) ? SkillDeliveryMethod.Inferred : Parse<SkillDeliveryMethod>(r.deliveryMethod, where);
            bool damaging = BattleSkill.HasDamage(kind, r.power);
            bool ultimate = !string.IsNullOrEmpty(r.ultimateOf);
            if (ultimate)
            {
                var original = BattleSkills.Find(r.ultimateOf);
                if (original == null || original.UltimateOf != null || original.Element != element || original.Kind != kind ||
                    r.uses >= original.MaxUses)
                    throw new InvalidDataException(where + ": an Ultimate needs an original of the same element and kind, with more uses.");
            }
            if (damaging ? r.power < 40 || r.power > (ultimate ? 225 : 220) : r.power != 0)
                throw new InvalidDataException(where + ": power is outside the supported range.");
            if (r.uses < 1 || r.uses > 30 || r.statusTurns < 0 || r.statusTurns > 5) throw new InvalidDataException(where + ": uses or duration out of range.");
            bool anyEffect = r.hits != 1 || r.pierce > 0 || r.breakShield || r.shieldPierce > 0 || r.lifesteal > 0 || r.critBonus > 0 ||
                r.finisherBonus > 0 || r.finisherThreshold > 0 || applies != ElementalCondition.None || r.conditionTurns > 0 ||
                exploits != ElementalCondition.None || r.exploitBonus > 0 || r.consumes || r.consumesPoison || r.selfHeal > 0 ||
                r.cleanseSelf || r.reflect > 0 || r.disrupt > 0 || delivery != SkillDelivery.Standard;
            try
            {
                var effects = anyEffect ? new SkillEffects(r.hits, r.pierce, r.breakShield, r.shieldPierce, r.lifesteal, r.critBonus,
                    r.finisherThreshold, r.finisherBonus, applies, r.conditionTurns, exploits, r.exploitBonus, r.consumes, r.consumesPoison,
                    r.selfHeal, r.cleanseSelf, r.reflect, r.disrupt, delivery, conditionHits:r.conditionHits) : null;
                return new BattleSkill(r.id, r.name, element, 0, r.power, kind, status, r.statusTurns, r.unlockLevel, behavior,
                    maxUses: r.uses, effects: effects,
                    supportOffencePercent:r.supportOffencePercent, supportDefencePercent:r.supportDefencePercent,
                    supportCriticalPoints:r.supportCriticalPoints, shieldHpPercent:r.shieldHpPercent,
                    applicationChancePercent:r.applicationChancePercent, deliveryMethod:method, ultimateOf:ultimate ? r.ultimateOf : null);
            }
            catch (ArgumentException error)
            {
                throw new InvalidDataException(where + ": " + error.Message, error);
            }
        }

        private static T Parse<T>(string value, string where) where T : struct
        {
            if (string.IsNullOrEmpty(value) || !Enum.TryParse(value, false, out T parsed) || !Enum.IsDefined(typeof(T), parsed))
                throw new InvalidDataException(where + ": unknown " + typeof(T).Name + " '" + value + "'.");
            return parsed;
        }
    }
}
#endif
