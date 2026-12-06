using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Aevareth.Adventure;
using Aevareth.UI;
using UnityEditor;
using UnityEngine;

namespace Aevareth.Editor
{
    public static partial class CompletedSkillBaselineAudit
    {
        private const string InventoryHeader = "skill,displayName,element,kind,type,category,deliveryMethod,hitDelivery,tier,target,behavior," +
            "power,uses,hits,effectComponents,description,status,durationTurns,durationHits,applicationChance,condition,conditionTurns," +
            "conditionHits,exploits,exploitBonus,consumesCondition,consumesPoison,offenceModifier,defenceModifier,criticalModifier," +
            "healing,lifeSteal,shieldHp,reflection,legacyPiercing,additionalDefencePiercing,shieldPiercing,breakShield,criticalBonus," +
            "finisherThreshold,finisherBonus,cleanse,disruptUses,nominalUnlock,assignedActiveFamilies,actualFamilyUnlocks," +
            "prefab,prefabGuid,prefabRune,cardIcon,castSeconds,phaseTiming,strikeMarkers,spriteTracks,particleTracks,persistentTracks," +
            "audioBindings,readiness,visualProductionSpecification,registry,prototypeId,technicalVerification,documentedVisualEvidence";

        public static void ExportSkillAudit()
        {
            ExportInventory();
            ExportFamilySkillAudit();
        }

        [MenuItem("Tools/Aevareth/Skills/Export Published Skill Inventory")]
        public static void ExportInventory()
        {
            Validate();
            string output = ResolveInventoryOutput();
            var catalog = AssetDatabase.LoadAssetAtPath<BattleSkillPresentationCatalog>(SkillCueImportAuthoring.CatalogPath);
            var families = LoadActiveFamilies();
            var evidence = ReadVisualReceipts();
            var published = SortInventory(BattleSkills.All).Select(skill => InventoryRow(skill, catalog.Find(skill.Id), families, evidence))
                .Prepend(InventoryHeader).ToArray();
            var unpublished = BattleSkillPipeline.All.Where(skill => !BattleSkills.IsAvailable(skill.Id)).ToArray();
            var prototypes = new[] { InventoryHeader };
            if (unpublished.Length > 0)
            {
                var lab = SkillPrototypeCatalog.Load().ToDictionary(prototype => prototype.Record.id, StringComparer.Ordinal);
                prototypes = SortInventory(unpublished).Select(skill => InventoryRow(skill, null, families, evidence,
                    lab[BattleSkillPipeline.PrototypeIdOf(skill.Id)])).Prepend(InventoryHeader).ToArray();
            }

            File.WriteAllText(Path.Combine(output, "skill-catalog-inventory.csv"), string.Join("\n", published) + "\n");
            File.WriteAllText(Path.Combine(output, "skill-pipeline-unpublished.csv"), string.Join("\n", prototypes) + "\n");
            Debug.Log($"AEVARETH_SKILL_INVENTORY published={published.Length - 1} unpublished={prototypes.Length - 1} output={output}");
        }

        private static string ResolveInventoryOutput()
        {
            string output = Environment.GetEnvironmentVariable("AEVARETH_SKILL_INVENTORY_DIRECTORY");
            output = Path.GetFullPath(string.IsNullOrWhiteSpace(output) ? "docs" : output);
            string assets = Path.GetFullPath(Application.dataPath);
            if (string.Equals(output, assets, StringComparison.OrdinalIgnoreCase) ||
                output.StartsWith(assets + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Write the skill inventory outside Assets.");
            Directory.CreateDirectory(output);
            return output;
        }

        private static MonsterDefinition[] LoadActiveFamilies() => ElementalWorldContent.ReadProductionMonsters().Where(family => !family.retired)
            .OrderBy(family => family.id, StringComparer.Ordinal)
            .Select(family => AssetDatabase.LoadAssetAtPath<MonsterDefinition>(Root + "Data/Adventure/Monsters/" + family.id + ".asset"))
            .ToArray();

        private static IEnumerable<BattleSkill> SortInventory(IEnumerable<BattleSkill> skills) => skills
            .OrderBy(skill => skill.Element).ThenBy(skill => skill.UnlockLevel).ThenBy(skill => skill.Id, StringComparer.Ordinal);

        private static string InventoryRow(BattleSkill skill, BattleSkillPresentation owner, MonsterDefinition[] families,
            Dictionary<string, string> evidence, SkillPrototype prototype = null)
        {
            var effects = skill.Effects;
            var grants = families.Select(family => (family.Id, Level: SkillLearning.UnlockLevel(family, skill)))
                .Where(grant => grant.Level > 0).ToArray();
            var sequence = owner != null ? owner.AuthoredSequence : null;
            var aura = owner != null ? owner.GetComponentInChildren<SkillStatusPresentation>(true)?.Aura : null;
            bool shieldOrbit = aura != null && aura.HasShieldOrbit;
            var shieldStyle = shieldOrbit ? aura.FrontRibbon.Style : null;
            var persistent = owner != null && !shieldOrbit
                ? owner.GetComponentsInChildren<SkillPersistentArtwork>(true) : Array.Empty<SkillPersistentArtwork>();
            string persistentTracks = string.Join(";", persistent.Select(PersistentTracks));
            if (shieldOrbit) persistentTracks = $"{aura.RearRibbon.name}:rear orbit;{aura.FrontRibbon.name}:front orbit";
            if (shieldStyle != null)
            {
                persistentTracks += FormattableString.Invariant(
                    $";master={AssetReference(shieldStyle.Master)};style={AssetReference(shieldStyle)};gather={shieldStyle.GatherSeconds:R}s;orbit={shieldStyle.Period:R}s;absorption;expiry={shieldStyle.ExpireSeconds:R}s");
                if ((effects?.ReflectPercent ?? 0) > 0) persistentTracks += ";reflection";
            }
            string prefab = AssetReference(owner);
            return CsvRow(new object[]
            {
                skill.Id, skill.DisplayName, skill.Element, skill.Kind, skill.Type, skill.Category, skill.DeliveryMethod,
                effects?.Delivery ?? SkillDelivery.Standard, skill.Tier, skill.Target, skill.Behavior, skill.PowerPercent,
                skill.MaxUses, skill.HitCount, skill.EffectComponents, skill.Description, skill.Status, skill.DurationTurns,
                skill.DurationHits, skill.ApplicationChancePercent, effects?.Applies ?? ElementalCondition.None,
                effects?.ConditionTurns ?? 0, effects?.ConditionHits ?? 0, effects?.Exploits ?? ElementalCondition.None,
                effects?.ExploitBonusPercent ?? 0, effects?.ConsumesCondition == true, effects?.ConsumesPoison == true,
                skill.SupportOffencePercent, skill.SupportDefencePercent, skill.SupportCriticalPoints,
                effects?.SelfHealPercent ?? 0, (effects?.LifestealPercent ?? 0) + (skill.Behavior == SkillBehavior.Drain ? 20 : 0),
                skill.Kind == SkillKind.Shield ? skill.ShieldHpPercent : 0, effects?.ReflectPercent ?? 0,
                skill.Behavior == SkillBehavior.Piercing, effects?.PiercePercent ?? 0, effects?.ShieldPiercePercent ?? 0,
                effects?.BreakShield == true || skill.Behavior == SkillBehavior.Shatter, effects?.CriticalBonusPoints ?? 0,
                effects?.FinisherThresholdPercent ?? 0, effects?.FinisherBonusPercent ?? 0,
                effects?.CleanseSelf == true || skill.Behavior == SkillBehavior.Cleanse, effects?.DisruptUses ?? 0,
                skill.UnlockLevel, string.Join(";", grants.Select(grant => grant.Id)),
                string.Join(";", grants.Select(grant => FormattableString.Invariant($"{grant.Id}:{grant.Level}"))), prefab,
                prefab.Length == 0 ? string.Empty : AssetDatabase.AssetPathToGUID(prefab),
                owner != null ? AssetReference(owner.Artwork) : string.Empty,
                owner != null ? AssetReference(SkillArtworkView.Resolve(skill)) : string.Empty,
                owner != null ? (float?)owner.Duration : null, owner != null ? PhaseTiming(owner) : string.Empty,
                sequence != null ? string.Join(";", sequence.StrikeMarkers.Select(marker => marker.ToString("R", CultureInfo.InvariantCulture))) : string.Empty,
                sequence != null ? string.Join(";", sequence.Sprites.Select(SpriteTrack)) : string.Empty,
                sequence != null ? string.Join(";", sequence.Particles.Concat(sequence.ImpactParticles).Select(ParticleTrack)) : string.Empty,
                persistentTracks, owner != null ? AudioBindings(owner, persistent, shieldOrbit ? aura : null) : string.Empty,
                prototype?.Readiness ?? skill.Readiness, prototype?.Record.placeholder ?? skill.VisualProductionSpecification,
                owner != null ? "BattleSkills.All" : "BattleSkillPipeline.All",
                BattleSkillPipeline.PrototypeIdOf(skill.Id), owner != null ? "Saved prefab, rune, sprite and cue bindings resolved" : "Runtime definition loaded",
                shieldStyle != null ? "docs/elemental-shield-production.md" :
                    owner != null && evidence.TryGetValue(skill.DisplayName, out string receipt) ? receipt : string.Empty
            });
        }

        private static string PhaseTiming(BattleSkillPresentation owner) => FormattableString.Invariant(
            $"preparation={owner.PreparationTime:R};release={owner.ReleaseTime:R};contact={owner.ContactTime:R};recovery={owner.RecoveryTime:R}");

        private static string SpriteTrack(SkillAuthoredSequence.SpriteTrack track) => FormattableString.Invariant(
            $"{track.Image.name}:{track.Anchor}@{track.Start:R}-{track.End:R}:{track.Frames.Length}frames/{track.FramesPerSecond:R}fps:{AssetReference(track.Frames.FirstOrDefault())}{(track.Suppressed ? ":suppressed" : "")}");

        private static string ParticleTrack(SkillAuthoredSequence.ParticleTrack track) => FormattableString.Invariant(
            $"{(track.System != null ? track.System.name : "unbound")}:{track.Anchor}@{track.Start:R}-{track.End:R}{(track.Impact ? ":contact" : "")}{(track.Suppressed ? ":suppressed" : "")}");

        private static string PersistentTracks(SkillPersistentArtwork artwork) => string.Join(";", artwork.Loops
            .Select(track => FormattableString.Invariant($"{track.Image?.name}:{track.Frames.Length}frames/{track.FramesPerSecond:R}fps:{AssetReference(track.Frames.FirstOrDefault())}"))
            .Append($"{artwork.name}:reaction:{artwork.ReactionFrames.Length}frames:{AssetReference(artwork.ReactionFrames.FirstOrDefault())}"));

        private static string AudioBindings(BattleSkillPresentation owner, SkillPersistentArtwork[] persistent, SkillAuraPresentation orbit)
        {
            var bindings = new List<string>();
            Add("charge", owner.Cue(0));
            Add("release", owner.Cue(1));
            Add("impact", owner.Cue(2));
            Add("block", owner.Cue(3));
            Add("recovery", owner.RecoveryCue);
            Add("comboImpact", owner.ComboImpactCue);
            for (int i = 0; i < owner.ImpactStrikeCues.Count; i++) Add("impact" + (i + 1), owner.ImpactStrikeCues[i]);
            for (int i = 0; i < owner.BlockStrikeCues.Count; i++) Add("block" + (i + 1), owner.BlockStrikeCues[i]);
            foreach (var artwork in persistent)
            {
                Add(artwork.name + "/hit", artwork.HitCue);
                Add(artwork.name + "/exit", artwork.ExitCue);
            }
            if (orbit != null)
            {
                Add(orbit.name + "/hit", orbit.HitCue);
                Add(orbit.name + "/exit", orbit.ExitCue);
            }
            return string.Join(";", bindings);

            void Add(string phase, AudioClip clip)
            {
                if (clip != null) bindings.Add(phase + "=" + AssetReference(clip));
            }
        }

        private static string AssetReference(UnityEngine.Object asset)
        {
            if (asset == null) return string.Empty;
            string path = AssetDatabase.GetAssetPath(asset);
            return asset is Sprite ? path + "#" + asset.name : path;
        }

        // These tracked receipts describe earlier desktop reviews of the named releases. A binding check does not rerun them.
        private static Dictionary<string, string> ReadVisualReceipts()
        {
            const string worldAudit = "docs/skill-animation-visual-audit.md";
            const string starterDesigns = "docs/native-skill-preparation.md";
            const string releaseAudit = "docs/skill-system-audit.md#native-starter-release";
            var evidence = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string line in File.ReadLines(worldAudit).SkipWhile(line => line != "## Individual skill observations"))
            {
                var cells = line.Split('|');
                if (cells.Length == 6 && cells[1].Trim() != "Skill" && !cells[1].Contains("---"))
                    evidence[cells[1].Trim()] = worldAudit;
            }
            foreach (string line in File.ReadLines(starterDesigns).SkipWhile(line => line != "## Current state").Skip(1)
                .TakeWhile(line => !line.StartsWith("## ", StringComparison.Ordinal)))
            {
                var cells = line.Split('|');
                if (cells.Length == 8 && cells[1].Trim() != "Element" && !cells[1].Contains("---"))
                    foreach (string cell in cells.Skip(2).Take(5)) evidence[cell.Trim()] = releaseAudit;
            }
            foreach (string name in new[] { "Bedrock Stance", "Scale Temper", "Storyweave" }) evidence[name] = releaseAudit;
            evidence["Timberfall"] = evidence["Bark Palisade"] = "docs/wood-skill-expansion.md";
            evidence["Dawnpetal Mend"] = "docs/grass-skill-expansion.md";
            evidence["Ferric Salvo"] = "docs/metal-skill-expansion.md";
            evidence["Hollow Curse"] = "docs/hollow-curse-presentation.md";
            evidence["Zenith Crown Ray"] = evidence["Abyssal Pressure Beam"] = "docs/skill-inventory.md#december-6-elemental-beams";
            evidence["Mirrorpool Shield"] = "docs/water-shield-orbit.md";
            evidence["Geode Eruption"] = evidence["Shatter Bloom"] = "docs/target-centered-skill-expansion.md";
            evidence["Grid Shear"] = evidence["Undertow Collapse"] = evidence["Thornbind"] =
                "docs/target-centered-skill-expansion.md#grid-shear-undertow-collapse-and-thornbind";
            evidence["Wyrmcoil Judgment"] = evidence["Alloy Reforge"] =
                "docs/target-centered-skill-expansion.md#larger-formations-and-support";
            evidence["Heartwood Cadence"] = evidence["Clearvault Ward"] =
                "docs/target-centered-skill-expansion.md#heartwood-cadence-and-clearvault-ward";
            foreach (string name in new[] { "Thunderhead Verdict", "Hurricane Eye", "Spirewind Tornado", "Molten Fault",
                "Gravewake Phantom", "Breakwater Tsunami", "Iceberg Rise", "Whitecrag Avalanche", "Needlestorm Rain", "Meteor Crown" })
                evidence[name] = "docs/target-centered-skill-expansion.md#thunder-storms-and-heavy-formations";
            return evidence;
        }

        private static string CsvRow(IEnumerable<object> values) => string.Join(",", values.Select(value =>
        {
            string cell = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
            return cell.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0 ? cell : '"' + cell.Replace("\"", "\"\"") + '"';
        }));
    }
}
