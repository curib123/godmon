using System;
using Aevareth.Adventure;
using UnityEngine;

namespace Aevareth.UI
{
    public enum SkillVfxShape
    {
        Spiral, Converge, Crown, Lattice, Vortex, Fountain, Lance, Crescent,
        Orbit, Rain, Fragments, Eruption, Wave, Fork, Petals, Lens
    }

    /// <summary>Authored presentation data only. No battle state or gameplay randomness.</summary>
    [Serializable]
    public struct SkillVfxRecipe
    {
        public string SkillId, Motif;
        public MapElement Element;
        public SkillRole Role;
        public SkillBehavior Behavior;
        public int Seed, Variant, ContactParticles;
        public float Size, Bend, Spin, Camera, Tilt;
        public Color Primary, Secondary;
        [Header("Native phase design (presentation only)")]
        public int DesignVersion, Formation;
        public SkillVfxShape ChargeShape, FlightShape, ContactShape, AfterglowShape;
        [Range(.1f,1f)] public float Intensity;
        [Range(.4f,1.8f)] public float Spread;
        [Range(.4f,1.6f)] public float TrailWidth;
        public AnimationCurve ChargeEnvelope, FlightEnvelope, ContactEnvelope, AfterglowEnvelope;
        public bool Self => Role==SkillRole.Buff||Role==SkillRole.Shield;
    }

    public static class SkillVfxRecipes
    {
        // Native learnset order: six original roles followed by their six tactical variants.
        private static readonly string[][] Motifs =
        {
            new[]{"Spiralling leaf dart","Whipping thorn vine","Crown of new leaves","Interwoven root aegis","Coiling thorn snare","Worldtree leaf surge","Piercing seed spear","Returning bramble sap","Orbiting earthen runes","Rising cleansing petals","Roots eroding armor","Radial worldroot eruption"},
            new[]{"Pearled bubble stream","Crescent water blade","Tidal focus ripples","Curved aqua curtain","Descending undertow vortex","Rolling tidal crests","Compressed pressure needle","Returning leech current","Deepwater bubble orbit","Purifying rain halo","Armor-eroding rainfall","Abyssal geyser rupture"},
            new[]{"Ember comet and ash","Three blazing claw arcs","Kindling flame spiral","Crown of warding fire","Lingering scorch bloom","Layered inferno crests","White-hot cinder lance","Phoenix fang and returning embers","Furnace focus corona","White ash renewal plume","Molten armor fragments","Caldera fissure eruption"},
            new[]{"Feathered gale dart","Sweeping sky talons","Rising tailwind ribbons","Braided wind veil","Vacuum binding funnel","Corkscrew tempest","Compressed vacuum needle","Siphoning feather crescent","Cloudguard vapor orbit","Clear-skies dispelling breath","Crossed shearing gusts","Heaven-dividing air blades"},
            new[]{"Branching spark bolt","Zigzag thunder claws","Overcharge spark crown","Faceted static lattice","Voltage-draining cage","Storm lance descent","Braided arc needle","Returning battery arcs","Orbiting circuit guard","Grounding sparks and ward","Ion-corroded fragments","Forked thunderbreak shock"},
            new[]{"Faceted frost shard","Glacier fang crescents","Rime crystal crown","Interlocking ice facets","Cold-snap crystal ring","Ascending frost monoliths","Narrow permafrost lance","Returning rime mist","Prismatic crystal focus","Melting thawing ward","Shattered brittle armor","Glacial crystal rupture"},
            new[]{"Radiant ray and star dust","Dawn blade crescent","Beacon star crown","Twin halo shield","Dazzling crossburst","Solar chorus rays","Prismatic light needle","Returning dawn feathers","Sunward radiant guard","Purifying halo ascent","Revealing focused rays","Daybreak judgment pillar"},
            new[]{"Umbra sphere and violet smoke","Crossed night crescents","Umbral moon focus","Folded night mantle","Dread-mark tendrils","Collapsing eclipse","Needle of black glass","Returning night-feast motes","Veiled guardian orbit","Void-cleansing implosion","Hollow armor fragments","Oblivion rift eruption"},
            new[]{"Venom droplet and mist","Twin toxic fang arcs","Fungal spore crown","Rotating spore shield","Virulent flower bloom","Miasma billowing burst","Caustic acid needle","Returning parasitic spores","Venom-focus double helix","Clear antidote ward","Corrosive petal rain","Plague spore eruption"},
            new[]{"Concentric mind bolt","Astral palm crescent","Clairvoyant star eye","Triple psychic lens","Fractured mind orbit","Astral singularity","Piercing thought prism","Returning essence ribbons","Telekinetic mindguard","Lucid cleansing lens","Fractured armor orbit","Reality-splitting rays"},
            new[]{"Stratified stone shard","Three sediment cleaves","Ochre cairn crown","Interlocking basalt ward","Settling mineral snare","Fault-line rise","Flint needle","Returning amber grit","Orbiting strata","Ivory dust clearing","Weathered armor chips","Terrace upheaval"},
            new[]{"Jade scale flight","Bronze claw arc","Crest of scales","Overlapping scale ward","Crimson talon seal","Coiling drake wake","Horn lance","Returning scale spiral","Jade crest orbit","Molted scale clearing","Bronze armor rakes","Three-claw fracture"},
            new[]{"Opal thread dart","Woven star crescent","Constellation crown","Interwoven opal ward","Rose thread bind","Teal star weave","Narrow fate needle","Returning pearl ribbon","Woven constellation","Unraveling veil","Frayed armor threads","Constellation convergence"},
            new[]{"Forged steel bolt","Twin plate cleaves","Riveted ingot crown","Interlocking plate ward","Clamping steel ring","Rising anvil strike","Tempered steel needle","Returning filings","Orbiting plates","Polishing sheen","Dented armor plates","Hammerfall"},
            new[]{"Sapphire shard","Twin facet arcs","Quartz point crown","Faceted prism ward","Refracting snare","Crystal spire rise","Prismatic needle","Returning glints","Orbiting facets","Clarifying refraction","Cracked armor facets","Spire cascade"},
            new[]{"Cedar splinter dart","Twin grain cleaves","Growth-ring crown","Plank shield ward","Root bind","Timber rise","Heartwood spike","Returning sap","Orbiting rings","Seasoned clearing","Split armor bark","Felling stroke"},
            new[]{"Sea-glass drop","Twin pane arcs","Leaded pane crown","Translucent pane ward","Glazed snare","Pane cascade","Thin glass needle","Returning reflections","Orbiting panes","Clear-glass cleanse","Frosted armor shards","Shattering pane"},
            new[]{"Twinned bolt","Split arcs","Fused crown","Interlocking halves ward","Paired binding","Converging surge","Seamed needle","Returning halves","Orbiting pair","Rebalancing seam","Mismatched armor shards","Fusion convergence"},
            new[]{"Circuit pulse","Twin trace arcs","Node crown","Hex grid ward","Lockdown loop","Signal surge","Laser trace needle","Returning packets","Orbiting nodes","System reset","Glitched armor plates","Overclock burst"}
        };
        private static readonly Color[] Primaries =
        {
            new Color(.40f,.95f,.20f),new Color(.12f,.72f,1f),new Color(1f,.26f,.045f),
            new Color(.32f,1f,.82f),new Color(1f,.81f,.12f),new Color(.45f,.86f,1f),
            new Color(1f,.88f,.43f),new Color(.62f,.23f,.96f),new Color(.52f,.97f,.12f),new Color(.94f,.34f,1f),new Color(.76f,.53f,.27f),new Color(.24f,.67f,.49f),new Color(.92f,.69f,.78f),
            new Color(.66f,.71f,.78f),new Color(.40f,.50f,.98f),new Color(.64f,.36f,.24f),new Color(.22f,.76f,.70f),new Color(.90f,.28f,.42f),new Color(.78f,.30f,1f)
        };
        private static readonly Color[] Secondaries =
        {
            new Color(1f,.89f,.42f),new Color(.78f,1f,1f),new Color(1f,.87f,.42f),
            new Color(.91f,1f,.97f),new Color(.77f,.92f,1f),new Color(.92f,.97f,1f),
            new Color(1f,.99f,.86f),new Color(.99f,.35f,.77f),new Color(.90f,.42f,1f),new Color(.43f,.93f,1f),new Color(.94f,.88f,.69f),new Color(.73f,.38f,.25f),new Color(.36f,.80f,.76f),
            new Color(.80f,.58f,.32f),new Color(.86f,.94f,1f),new Color(.93f,.74f,.42f),new Color(.86f,.98f,.96f),new Color(1f,.80f,.35f),new Color(.80f,.70f,1f)
        };
        private static readonly float[] Spins={1.3f,.9f,1.8f,2.5f,3.2f,.65f,.8f,-1.5f,1.1f,-1.9f,.35f,-.75f,1.05f,.5f,-1.2f,.6f,-.4f,1.4f,2.2f};
        private static readonly SkillVfxShape[] Charges={SkillVfxShape.Spiral,SkillVfxShape.Converge,SkillVfxShape.Crown,SkillVfxShape.Lattice,SkillVfxShape.Vortex,SkillVfxShape.Fountain,
            SkillVfxShape.Lance,SkillVfxShape.Crescent,SkillVfxShape.Orbit,SkillVfxShape.Petals,SkillVfxShape.Fragments,SkillVfxShape.Eruption};
        private static readonly SkillVfxShape[] Flights={SkillVfxShape.Spiral,SkillVfxShape.Crescent,SkillVfxShape.Fountain,SkillVfxShape.Lattice,SkillVfxShape.Vortex,SkillVfxShape.Wave,
            SkillVfxShape.Lance,SkillVfxShape.Converge,SkillVfxShape.Orbit,SkillVfxShape.Rain,SkillVfxShape.Fragments,SkillVfxShape.Fork};
        private static readonly SkillVfxShape[] Contacts={SkillVfxShape.Petals,SkillVfxShape.Crescent,SkillVfxShape.Crown,SkillVfxShape.Lattice,SkillVfxShape.Vortex,SkillVfxShape.Eruption,
            SkillVfxShape.Lance,SkillVfxShape.Converge,SkillVfxShape.Orbit,SkillVfxShape.Fountain,SkillVfxShape.Fragments,SkillVfxShape.Fork};
        private static readonly SkillVfxShape[] Residues={SkillVfxShape.Rain,SkillVfxShape.Crescent,SkillVfxShape.Petals,SkillVfxShape.Lattice,SkillVfxShape.Vortex,SkillVfxShape.Fountain,
            SkillVfxShape.Lance,SkillVfxShape.Converge,SkillVfxShape.Orbit,SkillVfxShape.Crown,SkillVfxShape.Fragments,SkillVfxShape.Eruption};
        public static SkillVfxRecipe For(BattleSkill skill)
        {
            if(skill==null)throw new ArgumentNullException(nameof(skill));
            int index=0;var pool=BattleSkills.NativeLearnset(skill.Element);
            while(index<pool.Count&&pool[index].Id!=skill.Id)index++;
            if(index>=pool.Count)throw new ArgumentException("Skill is not in its native presentation catalog.",nameof(skill));
            int element=(int)skill.Element;bool variant=index>=6;
            int shape=index%Charges.Length;
            var motifs=Motifs[element];
            float power=Mathf.InverseLerp(55,350,skill.PowerPercent);
            return new SkillVfxRecipe
            {
                SkillId=skill.Id,Motif=index<motifs.Length?motifs[index]:skill.DisplayName,Element=skill.Element,Role=skill.Role,Behavior=skill.Behavior,
                Seed=StableSeed(skill.Id),Variant=variant?1:0,
                ContactParticles=skill.Kind==SkillKind.Direct?56:skill.Kind==SkillKind.Shield?48:40,
                Size=.86f+power*.29f+(variant?.08f:0),
                Bend=skill.Behavior==SkillBehavior.Piercing?9f:38f+element*6f+(variant?18f:0),
                Spin=Spins[element],
                Camera=skill.Role==SkillRole.Direct?.70f:skill.Role==SkillRole.Buff?.25f:skill.Role==SkillRole.Shield?.33f:.49f,
                Tilt=(element%2==0?1:-1)*(skill.Role==SkillRole.Direct?.40f:.15f),
                Primary=Primaries[element],Secondary=Secondaries[element],
                DesignVersion=2,Formation=index,ChargeShape=Charges[shape],FlightShape=Flights[shape],
                ContactShape=Contacts[shape],AfterglowShape=Residues[shape],
                Intensity=.76f,Spread=.78f+element*.035f+(variant?.12f:0),
                TrailWidth=skill.Behavior==SkillBehavior.Piercing?.58f:1,
                ChargeEnvelope=Envelope(0,.22f+element*.012f,.58f,1,0),
                FlightEnvelope=Envelope(0,.12f,.82f,.92f,0),
                ContactEnvelope=Envelope(.88f,.10f+shape*.006f,.94f,.24f,0),
                AfterglowEnvelope=Envelope(.32f,.20f+element*.008f,.68f,.28f,0)
            };
        }
        private static AnimationCurve Envelope(float start,float peakTime,float peak,float shoulder,float end)
        {
            var curve=new AnimationCurve(new Keyframe(0,start),new Keyframe(peakTime,peak),new Keyframe(.62f,shoulder),new Keyframe(1,end));
            curve.preWrapMode=curve.postWrapMode=WrapMode.ClampForever;
            return curve;
        }
        /// <summary>Populate only the new design block once; never replace an artist's legacy tuning.</summary>
        public static SkillVfxRecipe UpgradeDesign(SkillVfxRecipe existing,SkillVfxRecipe defaults)
        {
            if(existing.DesignVersion>=2)return existing;
            if(string.IsNullOrEmpty(existing.SkillId))return defaults;
            existing.DesignVersion=defaults.DesignVersion;existing.Formation=defaults.Formation;
            existing.ChargeShape=defaults.ChargeShape;existing.FlightShape=defaults.FlightShape;
            existing.ContactShape=defaults.ContactShape;existing.AfterglowShape=defaults.AfterglowShape;
            existing.Intensity=defaults.Intensity;existing.Spread=defaults.Spread;existing.TrailWidth=defaults.TrailWidth;
            existing.ChargeEnvelope=defaults.ChargeEnvelope;existing.FlightEnvelope=defaults.FlightEnvelope;
            existing.ContactEnvelope=defaults.ContactEnvelope;existing.AfterglowEnvelope=defaults.AfterglowEnvelope;
            return existing;
        }
        public static int StableSeed(string value)
        {unchecked{uint hash=2166136261;foreach(char c in value){hash^=c;hash*=16777619;}return (int)(hash&0x7fffffff);}}
    }
}
