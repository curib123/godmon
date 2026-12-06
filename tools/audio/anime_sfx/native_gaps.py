"""Original short foley scores for the native catalog additions."""

import numpy as np

from . import dsp, foley


STORM_SCORES = {
    'crystal-ultimate-lattice-spear': (481, 0.055, ("chime grit", "chime spring", "chip chime", "stone glass", "chip hush")),
    'glass-ultimate-razor-refract': (568, 0.047, ("glass hush", "vault-unfold chime", "slivers glass", "vault-guard glass", "chip chime")),
    'tech-ultimate-grid-shear': (408, 0.053, ("relay interlock", "grid servo", "shear plate", "vault-guard relay", "interlock hush")),
    'poison-ultimate-venomglass-dart': (346, 0.067, ("glass drop", "chip hiss", "chip drop", "vault-guard chip", "hush drop")),
    'electric-ultimate-lightning-strike': (131, 0.079, ("grit static", "thunder-roll spring", "thunder-snap chime", "stone static", "drop static")),
    'air-ultimate-spirewind-tornado': (178, 0.042, ("air fiber", "spire-wind gale-swells", "thud wind-lash", "plate gale-breath", "gale-breath fiber")),
    'dark-ultimate-abyssal-orb': (123, 0.069, ("spectral-breath hush", "spectral-rise grain", "spectral-grip thud", "stone spectral-breath", "hush grain")),
    'water-ultimate-breakwater-tsunami': (151, 0.091, ("undertow drop", "tide-lift wave-slam", "wave-slam thud", "plate undertow", "drop hush")),
    'mythic-ultimate-meteor-crown': (169, 0.071, ("mineral spring", "reentry chime", "meteor-quake iron", "stone chime", "grit mineral")),
    'electric-thunderhead-verdict': (158, .072, ('static grit', 'thunder-roll static', 'thunder-snap thunder-roll', 'plate static', 'static hush')),
    'air-hurricane-eye': (193, .087, ('hush grit', 'gale-swells gale-breath', 'gale-front thud', 'plate gale-breath', 'gale-breath hush')),
    'air-spirewind-tornado': (324, .034, ('fiber air', 'spire-wind grit', 'wind-lash grit', 'plate wind-lash', 'hush fiber')),
    'fire-molten-fault': (167, .063, ('grit magma', 'magma mineral', 'basalt magma', 'stone plate', 'magma hiss')),
    'dark-gravewake-phantom': (213, .091, ('spectral-breath grain', 'spectral-rise grain', 'spectral-grip chime', 'wood spectral-breath', 'spectral-breath hush')),
    'water-breakwater-tsunami': (137, .068, ('undertow drop', 'tide-lift undertow', 'wave-slam sap', 'plate wave-slam', 'undertow drop')),
    'ice-iceberg-rise': (182, .074, ('grit ice-creak', 'ice-creak chip', 'ice-brittle stone', 'stone chip', 'chip hush')),
    'ice-whitecrag-avalanche': (112, .054, ('powder grit', 'snow-roll powder', 'snow-crush grit', 'thud powder', 'powder hush')),
    'ice-needlestorm-rain': (514, .024, ('powder chip', 'needle-fall air', 'needle-tip chip', 'vault-guard needle-tip', 'slivers hush')),
    'mythic-meteor-crown': (153, .083, ('mineral grit', 'reentry spring', 'meteor-quake chime', 'stone meteor-quake', 'grit chime')),
}

# Each phase names its lead gesture and a quieter reply. Pitch and reply timing belong to the skill's score.
SCORES = {
    'grass-ultimate-thornbind': (191, 0.073, ('seed grain', 'heartwood-rise leaf', 'snap seed', 'wood plate', 'mulch leaf')),
    'water-ultimate-undertow-collapse': (129, 0.087, ('drop undertow', 'undertow tide-lift', 'breaker wave-slam', 'plate breaker', 'drop hush')),
    'fire-ultimate-flarecaster-salvo': (174, 0.069, ('grit heat', 'forge-quench iron', 'magma thud', 'iron plate', 'magma hush')),
    'air-ultimate-swiftwing-rush': (232, 0.048, ('air fiber', 'gale-swells wind-lash', 'wind-lash thud', 'plate wind-lash', 'gale-breath hush')),
    'electric-ultimate-chainspark-lash': (268, 0.056, ('iron static', 'thunder-roll spring', 'thunder-snap iron', 'plate static', 'iron hush')),
    'ice-ultimate-iceberg-rise': (189, 0.081, ('ice-creak hush', 'ice-creak mineral', 'ice-brittle thud', 'vault-guard chip', 'powder hush')),
    'light-ultimate-sunpierce-ray': (512, 0.045, ('glass chime', 'lens slivers', 'chime glass', 'vault-guard glass', 'glass hush')),
    'dark-ultimate-hexfang-bite': (130, 0.061, ('spectral-breath scale', 'spectral-rise fiber', 'wyrm-bite spectral-grip', 'plate spectral-grip', 'spectral-breath hush')),
    'poison-ultimate-toxic-spore-rain': (374, 0.079, ('drop seed', 'hiss air', 'chip drop', 'vault-guard chip', 'hiss hush')),
    'psychic-ultimate-psyshard-sigil': (283, 0.071, ('mineral chime', 'gravity hush', 'chip thud', 'plate chime', 'chime air')),
    'terra-ultimate-fault-shoulder': (114, 0.091, ('grit basalt', 'stone mineral', 'meteor-quake stone', 'plate basalt', 'grit hush')),
    'dragonic-ultimate-crown-vise': (161, 0.076, ('scale chime', 'wyrm-breath scale', 'wyrm-bite iron', 'plate scale', 'scale hush')),
    'mythic-ultimate-fable-accordion': (260, 0.092, ('page fiber', 'page air', 'thud page', 'plate wood', 'fiber hush')),
    'metal-ultimate-ferric-salvo': (203, 0.071, ('iron relay', 'spring iron', 'forge-lock iron', 'iron plate', 'interlock hush')),
    'crystal-ultimate-geode-eruption': (418, 0.053, ('mineral grit', 'chime stone', 'chip thud', 'iron glass', 'slivers hush')),
    'wood-ultimate-acorn-knock': (172, 0.083, ('seed wood', 'spring grain', 'seed thud', 'wood plate', 'leaf mulch')),
    'glass-ultimate-sliver-step': (608, 0.041, ('glass chip', 'slivers chime', 'shear glass', 'vault-guard glass', 'glass air')),
    'tech-ultimate-pulse-jammer': (452, 0.038, ('interlock relay', 'scan hush', 'latch relay', 'plate relay', 'interlock air')),
    'grass-ultimate-root-aegis': (166, 0.065, ('wood seed', 'heartwood-rise fiber', 'heartwood-break wood', 'wood plate', 'leaf hush', 'snap grain', 'mulch leaf')),
    'water-ultimate-mirrorpool-shield': (244, 0.079, ('drop plate', 'tide-lift undertow', 'wave-slam chime', 'plate breaker', 'drop hush', 'breaker glass', 'undertow drop')),
    'light-zenith-crown-ray': (524, .052, ('chime glass', 'lens chime', 'glass thud', 'vault-guard glass', 'chime hush')),
    'water-abyssal-pressure-beam': (124, .083, ('undertow drop', 'tide-lift undertow', 'wave-slam breaker', 'plate wave-slam', 'drop undertow')),
    'metal-ultimate-plate-latch': (214, 0.063, ("plate spring", "iron latch", "forge-lock plate", "iron thud", "chime grit", "plate spring", "grit iron")),
    'wood-ultimate-bough-lever': (152, 0.059, ("grain wood", "heartwood-rise fiber", "heartwood-break thud", "wood plate", "mulch grain")),
    'fire-ultimate-ember-mantle': (172, 0.075, ("heat grit", "forge-quench iron", "forge-lock spring", "plate stone", "hush iron", "plate magma", "magma hush")),
    'ice-ultimate-glacial-bastion': (282, 0.057, ("ice-creak hush", "ice-creak chime", "ice-brittle glass", "vault-guard chip", "chip powder", "ice-brittle thud", "powder hush")),
    'light-ultimate-radiant-lance-charge': (358, 0.048, ("chime plate", "lens spring", "thud chime", "vault-guard glass", "chime hush")),
    'terra-ultimate-mesa-overturn': (115, 0.083, ("stone grit", "grit mineral", "meteor-quake basalt", "plate stone", "grit hush")),
    'dragonic-ultimate-regal-piledive': (151, 0.055, ("scale wyrm-breath", "scale reentry", "thud scale", "stone scale", "scale hush")),
    'dark-ultimate-moonclaw-rend': (205, 0.087, ("spectral-breath chime", "spectral-grip fiber", "spectral-grip wood", "plate fiber", "hush chime")),
    'psychic-ultimate-orbitfall-breaker': (147, 0.095, ("chime gravity", "mineral grit", "meteor-quake chime", "vault-guard thud", "grit spectral-breath")),
    'grass-ultimate-leaf-dart': (175, .082, ('grain seed', 'heartwood-rise leaf', 'heartwood-break seed', 'wood plate', 'leaf mulch')),
    'electric-ultimate-lightning-dash': (312, .026, ('static grit', 'static spring', 'thunder-snap iron', 'plate static', 'static hush')),
    'electric-ultimate-faraday-lattice': (207, .065, ('spring plate', 'vault-unfold static', 'forge-lock chime', 'vault-guard plate', 'static spring', 'plate static', 'chime hush')),
    'wood-acorn-knock': (465, .021, ('seed leaf', 'seed air', 'seed wood', 'wood sap', 'leaf seed')),
    'wood-bough-lever': (209, .037, ('grain fiber', 'snap grain', 'wood grit', 'wood plate', 'fiber leaf')),
    'wood-sapwood-mend': (321, .062, ('sap grain', 'leaf sap', 'drop wood', 'fiber drop', 'leaf drop', 'drop leaf', 'fiber sap')),
    'wood-woven-bark': (176, .048, ('grain leaf', 'fiber wood', 'wood snap', 'wood stone', 'grain fiber', 'snap wood', 'leaf grain')),
    'wood-briar-tangle': (398, .029, ('leaf snap', 'fiber air', 'snap leaf', 'wood fiber', 'grain snap', 'fiber leaf', 'grain leaf')),
    'wood-timberfall': (148, .051, ('grain wood', 'hush air', 'thud snap', 'wood grit', 'fiber grain')),
    'wood-heartwood-cadence': (236, .039, ('fiber grain', 'heartwood-rise wood', 'heartwood-break snap', 'plate heartwood-break', 'mulch fiber')),
    'wood-bark-palisade': (228, .034, ('fiber wood', 'wood latch', 'grain snap', 'wood thud', 'leaf grain', 'snap chime', 'leaf hush')),
    'grass-dawnpetal-mend': (388, .047, ('leaf seed', 'air sap', 'drop leaf', 'wood sap', 'leaf air')),
    'metal-rivet-cast': (559, .017, ('latch plate', 'spring air', 'latch stone', 'stone plate', 'spring latch')),
    'metal-ferric-salvo': (342, .024, ('spring iron', 'latch hiss', 'iron grit', 'plate thud', 'latch grain')),
    'metal-seam-wedge': (249, .034, ('grain stone', 'iron spring', 'iron stone', 'plate stone', 'grit iron')),
    'metal-anneal-crack': (311, .043, ('hiss iron', 'hiss plate', 'stone spring', 'iron grit', 'hiss grit', 'iron hiss', 'grit hush')),
    'metal-plate-latch': (197, .054, ('plate spring', 'latch plate', 'plate latch', 'iron stone', 'spring plate', 'latch iron', 'plate grain')),
    'metal-tempered-focus': (420, .075, ('spring grit', 'plate air', 'iron chime', 'plate iron', 'chime grain', 'spring chime', 'plate grit')),
    'metal-alloy-reforge': (333, .044, ('forge-lock grain', 'forge-quench latch', 'forge-lock forge-quench', 'plate iron', 'iron forge-quench')),
    'glass-sliver-step': (731, .018, ('chip grit', 'air chip', 'chip glass', 'plate chip', 'grit glass')),
    'glass-hairline-trace': (615, .033, ('grain glass', 'air grit', 'chip grain', 'plate glass', 'grain chip', 'chip air', 'glass grit')),
    'glass-mirror-petals': (522, .045, ('glass chip', 'glass chime', 'chime glass', 'plate chip', 'glass air', 'chip chime', 'grit air')),
    'glass-clear-facet': (666, .074, ('hush glass', 'chip hush', 'glass drop', 'glass plate', 'hush drop', 'glass hush', 'hush air')),
    'glass-clearvault-ward': (608, .056, ('hush glass', 'vault-unfold chime', 'vault-seal spring', 'vault-guard glass', 'hush chime', 'vault-guard chime', 'vault-seal hush')),
    'glass-shatter-bloom': (708, .026, ('glass latch', 'air slivers', 'glass chip', 'plate hush', 'slivers glass')),
    'water-undertow-collapse': (307, .053, ('drop undertow', 'undertow drop', 'breaker sap', 'plate drop', 'drop undertow')),
    'crystal-lattice-spear': (467, .026, ('chime stone', 'chip air', 'stone chime', 'stone glass', 'chime grit')),
    'crystal-cleavage-step': (241, .032, ('grit stone', 'stone air', 'stone chip', 'stone plate', 'grit chip')),
    'crystal-facet-alignment': (387, .068, ('grit chip', 'glass chip', 'chime stone', 'plate chime', 'chime air', 'glass chime', 'chip air')),
    'crystal-geode-shell': (184, .058, ('stone grit', 'stone glass', 'stone latch', 'stone chip', 'stone hush', 'chime stone', 'grit glass')),
    'crystal-fracture-mark': (524, .045, ('chip stone', 'glass hush', 'chip stone', 'stone glass', 'chip grit', 'glass grit', 'stone air')),
    'crystal-geode-eruption': (238, .043, ('chime grit', 'thud mineral', 'stone chip', 'thud stone', 'grit chime')),
    'tech-pulse-jammer': (287, .027, ('relay scan', 'scan relay', 'relay stone', 'plate scan', 'relay hush', 'relay scan', 'scan hush')),
    'tech-servo-feint': (337, .015, ('servo latch', 'air servo', 'latch relay', 'plate latch', 'servo air')),
    'tech-offset-scan': (421, .038, ('scan relay', 'scan air', 'relay scan', 'plate relay', 'air scan', 'relay air', 'scan relay')),
    'tech-partition-field': (218, .051, ('relay plate', 'plate relay', 'plate scan', 'plate latch', 'relay plate', 'plate relay', 'scan air')),
    'tech-clock-sync': (575, .072, ('latch interlock', 'interlock scan', 'relay interlock', 'plate relay', 'interlock air', 'latch scan', 'interlock hush')),
    'tech-grid-shear': (485, .041, ('relay grid', 'grid servo', 'shear latch', 'plate relay', 'relay interlock')),
    'terra-bedrock-stance': (134, .058, ('grit stone', 'stone grain', 'stone thud', 'thud stone', 'grit grain', 'thud grit', 'grain air')),
    'dragonic-scale-temper': (264, .046, ('scale grain', 'scale spring', 'iron scale', 'stone scale', 'scale air', 'scale latch', 'grain scale')),
    'dragonic-wyrmcoil-judgment': (186, .039, ('scale wyrm-breath', 'wyrm-breath grit', 'wyrm-bite wyrm-breath', 'plate scale', 'hush scale')),
    'mythic-storyweave': (349, .081, ('page chime', 'fiber page', 'chime fiber', 'page wood', 'page chime', 'fiber glass', 'page hush')),
    **STORM_SCORES,
}


def storm_texture(voice, n, hz, seed):
    """Layer physical Foley primitives for each storm or impact gesture."""
    seconds = n / dsp.SR
    if voice == 'static':
        sparks = foley.crackle(n, 520, seed, lo=1150, hi=3950, cluster=3, ring_q=5)
        return sparks * dsp.swell(n, 0, seconds * .29, seconds * .82)
    if voice in ('thunder-roll', 'thunder-snap'):
        roll = dsp.bp(dsp.noise(n, seed, 'brown'), hz * .99, .8)
        if voice == 'thunder-roll':
            envelope = dsp.swell(n, 0, seconds * .65, seconds * .96)
            charge = foley.creak(n, np.linspace(38, 91, n), seed + 1, (hz, hz * 2.1, hz * 6), q=2.7)
            return (roll + charge * .34) * envelope
        layer = foley.thump(n, 0, hz * .64, seed + 1, decay=.108, drop=1.9, harmonics=.66, click=.12)
        static = foley.crackle(n, 1050, seed + 2, lo=1300, hi=4200, cluster=5, ring_q=4)
        return layer + (roll * .41 + static * .46) * dsp.expdecay(n, .047)
    if voice in ('gale-breath', 'gale-swells', 'gale-front', 'spire-wind', 'wind-lash'):
        lo, hi, peak, end, q, flutter, rate = {
            'gale-breath': (175, 1260, .33, .94, .58, .15, 8),
            'gale-swells': (195, 1860, .68, .98, .66, .34, 7),
            'gale-front': (150, 2490, .11, .81, .56, .22, 9),
            'spire-wind': (380, 3480, .63, .89, 1.44, .56, 24),
            'wind-lash': (450, 3650, .055, .52, 1.02, .10, 33),
        }[voice]
        air = foley.whoosh(n, 0, seconds * peak, seconds * end, seed,
                            f_lo=lo, f_hi=hi, q=q, flutter=flutter, flutter_rate=rate)
        if voice == 'gale-swells':
            return air + foley.whoosh(n, seconds * .31, seconds * .43, seconds * .59, seed + 1,
                                      f_lo=210, f_hi=1390, q=.6) * .36
        return air
    if voice in ('magma', 'basalt'):
        steam = foley.fizz(n, 1350, seed, lo=680, hi=3100)
        blisters = foley.bubbles(n, 39, seed + 1, r_min=2.4, r_max=6.8, rise=.29, until=seconds * .66)
        hiss = steam * dsp.swell(n, 0, seconds * .28, seconds * .91) + blisters * .39
        return hiss if voice == 'magma' else foley.stone_crack(n, 0, seed + 2, size=1.21) + hiss * .43
    if voice in ('spectral-breath', 'spectral-rise', 'spectral-grip'):
        opening = .41 if voice == 'spectral-rise' else .23
        breath = foley.whoosh(n, 0, seconds * opening, seconds * .94, seed,
                              f_lo=275, f_hi=1120, q=1.27, flutter=.54, flutter_rate=17)
        speech = foley.creak(n, np.linspace(71, 45 if voice == 'spectral-grip' else 91, n), seed + 1,
                            (hz * 1.6, hz * 3.04, hz * 7.1), q=3.1, roughness=.47)
        body = speech * dsp.swell(n, 0, seconds * .26, seconds * .92) * .43
        if voice == 'spectral-grip':
            body += foley.thump(n, 0, hz * .75, seed + 2, drop=1.65, decay=.071, harmonics=.63, click=.06)
        return breath * .68 + body
    if voice in ('tide-lift', 'wave-slam'):
        curl = foley.whoosh(n, 0, seconds * (.66 if voice == 'tide-lift' else .084), seconds * .91, seed,
                            f_lo=240, f_hi=2110, q=.72, flutter=.29, flutter_rate=15)
        wash = foley.splash(n, .014, seed + 1, size=.97, droplets=12, spread=.075)
        return curl + wash * (.31 if voice == 'tide-lift' else .86)
    if voice in ('ice-creak', 'ice-brittle'):
        if voice == 'ice-creak':
            tension = foley.creak(n, np.linspace(38, 115, n), seed,
                                  (hz * 1.7, hz * 4.18, hz * 7.6), q=4.4, roughness=.42)
            grit = foley.crumple(n, 445, seed + 1, lo=480, hi=3500, grain=.004)
            return (tension + grit * .46) * dsp.swell(n, 0, seconds * .55, seconds * .9)
        splinters = sum(foley.glass(n, when, hz * ratio, seed + i, decay=.048, gain=gain)
                        for i, (when, ratio, gain) in enumerate(((0, 2.05, .69), (.026, 2.88, .46), (.074, 3.6, .31))))
        return foley.stone_crack(n, 0, seed + 3, size=.93) + splinters
    if voice in ('powder', 'snow-roll', 'snow-crush'):
        powder = foley.crumple(n, 840, seed, lo=410, hi=3900, bands=6, grain=.006, alpha=2.3)
        rolling = dsp.swell(n, 0, seconds * (.60 if voice == 'snow-roll' else .16), seconds * .94)
        if voice == 'powder':
            return powder * rolling
        rubble = foley.gravel(n, 415, seed + 1, until=seconds * .79) * rolling
        if voice == 'snow-roll':
            return rubble + powder * rolling * .45
        return rubble + powder * rolling * .57 + foley.thump(n, .009, hz * .87, seed + 2, decay=.089,
                                                                drop=1.32, harmonics=.61, click=.06)
    if voice == 'needle-fall':
        air = foley.whoosh(n, 0, seconds * .56, seconds * .88, seed, f_lo=595, f_hi=2920, q=.85,
                            flutter=.52, flutter_rate=34)
        return air + foley.fizz(n, 420, seed + 1, lo=1210, hi=4030) * dsp.expdecay(n, .124) * .35
    if voice == 'needle-tip':
        ice = foley.glass(n, 0, hz * 1.19, seed, decay=.039)
        snow = foley.knock(n, .009, seed + 1, f=437 + hz * .19, decay=.031)
        return ice * .72 + snow * .79
    if voice == 'reentry':
        streak = foley.whoosh(n, 0, seconds * .73, seconds * .97, seed,
                               f_lo=235, f_hi=2770, q=.94, flutter=.24, flutter_rate=23)
        grit = foley.crumple(n, 660, seed + 1, lo=680, hi=3400, grain=.0029, at=seconds * .38)
        return streak + grit * dsp.swell(n, seconds * .38, seconds * .82, seconds) * .46
    if voice == 'meteor-quake':
        core = foley.thump(n, 0, hz * .67, seed, drop=1.62, decay=.12, harmonics=.67, click=.11)
        fracture = foley.stone_crack(n, .017, seed + 1, size=1.33)
        amber = foley.metal(n, .037, hz * 2.38, seed + 2, decay=.086, gain=.49)
        return core + fracture * .69 + amber
    return None


def texture(voice, n, hz, seed):
    """A close-miked material gesture capped to the game's useful midrange."""
    seconds = n / dsp.SR
    if voice in ('seed', 'wood', 'snap'):
        if voice == 'seed':
            return foley.seed_tap(n, 0, hz, seed)
        if voice == 'snap':
            return foley.wood_snap(n, 0, seed, f0=hz * 1.12, size=.68)
        return foley.wood(n, 0, hz, seed, decay=.047)
    if voice in ('leaf', 'fiber', 'grain', 'grit', 'page'):
        rate, low, high, grain = {
            'leaf': (650, 760, 4200, .0020),
            'fiber': (920, 460, 2500, .0030),
            'grain': (430, 370, 2700, .0045),
            'grit': (330, 490, 3300, .0040),
            'page': (780, 690, 3600, .0034),
        }[voice]
        return foley.crumple(n, rate, seed, lo=low, hi=high, bands=5, grain=grain) * dsp.ad(n, .006, .067)
    if voice in ('sap', 'drop'):
        return foley.splash(n, 0, seed, size=.35, droplets=4, spread=.095) if voice == 'sap' else foley.drip(n, 0, radius_mm=1.6)
    if voice == 'undertow':
        wash = foley.whoosh(n, 0, seconds * .42, seconds * .86, seed,
                            f_lo=460, f_hi=1650, q=1.34, flutter=.35, flutter_rate=12)
        caught = foley.bubbles(n, 28, seed + 1, r_min=1.8, r_max=4.2,
                               at=seconds * .14, until=seconds * .58, rise=.18)
        return wash + caught * .24
    if voice == 'breaker':
        spill = foley.splash(n, 0, seed, size=.56, droplets=7, spread=.085)
        return spill + foley.bubble(n, .033, radius_mm=3.9, gain=.29, rise=.05)
    if voice in ('plate', 'iron', 'spring', 'scale'):
        if voice == 'scale':
            return foley.wood(n, 0, hz * .92, seed, decay=.05) + foley.glass(n, .019, hz * 1.52, seed + 1, decay=.029) * .25
        decay, ratio = {'plate': (.065, .84), 'iron': (.041, .70), 'spring': (.078, 1.26)}[voice]
        return foley.metal(n, 0, hz * ratio, seed, decay=decay)
    if voice in ('glass', 'chip', 'chime'):
        decay, ratio = {'glass': (.054, 1.30), 'chip': (.023, 1.55), 'chime': (.077, 1.0)}[voice]
        return foley.glass(n, 0, hz * ratio, seed, decay=decay)
    if voice == 'slivers':
        return sum(foley.glass(n, seconds * offset, hz * pitch, seed + index, decay=.021, gain=gain)
                   for index, (offset, pitch, gain) in enumerate(((.07, .86, .34), (.20, 1.11, .53), (.34, 1.31, .70))))
    if voice == 'heartwood-rise':
        fibres = foley.creak(n, np.linspace(46, 128, n), seed, formants=(hz, hz * 2.25, hz * 4.6),
                             q=3.8, roughness=.43)
        soil = foley.gravel(n, 230, seed + 1, at=seconds * .12, until=seconds * .74)
        envelope = dsp.swell(n, .009, seconds * .55, seconds * .96)
        return (fibres + soil * .57) * envelope
    if voice == 'heartwood-break':
        trunk = foley.thump(n, 0, hz * .67, seed, drop=1.46, decay=.082, harmonics=.63, click=.07)
        splits = foley.wood_snap(n, .014, seed + 1, f0=hz * 1.63, size=.95)
        bark = foley.crumple(n, 430, seed + 2, lo=370, hi=2700, bands=5, grain=.004,
                            at=.029, until=.106)
        return trunk + splits * .67 + bark * .37
    if voice == 'mulch':
        leaves = foley.crumple(n, 490, seed, lo=520, hi=2800, bands=5, grain=.0035)
        soil = foley.gravel(n, 145, seed + 1, at=.019, until=.094)
        return (leaves + soil * .45) * dsp.ad(n, .008, .047)
    if voice == 'vault-unfold':
        seams = ((.03, .78, .61), (.30, 1.03, .84), (.56, 1.32, .70))
        glass = sum(foley.glass(n, seconds * at, hz * pitch, seed + index, decay=.049, gain=gain)
                    for index, (at, pitch, gain) in enumerate(seams))
        air = foley.whoosh(n, 0, seconds * .46, seconds * .91, seed + 3, f_lo=550, f_hi=2800, q=.75)
        return glass + air * .43
    if voice == 'vault-seal':
        outer = foley.glass(n, 0, hz * .97, seed, decay=.046)
        inner = foley.glass(n, .013, hz * 1.55, seed + 1, decay=.038)
        return outer + inner * .47 + foley.metal(n, .022, hz * .68, seed + 2, decay=.034) * .37
    if voice == 'vault-guard':
        rim = foley.knock(n, 0, seed, f=hz * .82, decay=.023)
        flex = foley.glass(n, .018, hz * .63, seed + 1, decay=.036)
        return rim + flex * .54
    if voice == 'mineral':
        vibration = foley.creak(n, np.linspace(69, 131, n), seed, formants=(hz, hz * 2.36, hz * 5.1), q=4.3)
        grit = foley.crumple(n, 410, seed + 1, lo=460, hi=2800, bands=4, grain=.0034)
        return (vibration + grit * .25) * dsp.swell(n, .012, seconds * .54, seconds)
    if voice == 'stone':
        return foley.stone_crack(n, 0, seed, size=.84)
    if voice == 'thud':
        return foley.thump(n, 0, hz, seed, drop=1.23, decay=.075, click=.11)
    if voice in ('latch', 'relay', 'interlock'):
        click = foley.knock(n, 0, seed, f=hz * 2.2, decay=.011)
        if voice == 'latch':
            return click + foley.metal(n, .016, hz * 1.3, seed + 1, decay=.019) * .3
        gap = .026 if voice == 'interlock' else .013
        return click + foley.knock(n, gap, seed + 1, f=hz * 2.75, decay=.012, gain=.50)
    if voice in ('scan', 'servo'):
        ratios = (.75, 1.6) if voice == 'servo' else (1.45, 1.1)
        sweep = np.linspace(hz * ratios[0], hz * ratios[1], n)
        return dsp.fm(sweep, 2.02, .42, n) * dsp.ad(n, .004, .028 if voice == 'scan' else .058)
    if voice == 'grid':
        bars = dsp.partials((hz, hz * 1.5, hz * 2.03), (.75, .38, .18), (.042, .032, .023), n)
        for index, (offset, pitch) in enumerate(((.18, 1.19), (.37, 1.51), (.58, 1.80))):
            bars += foley.knock(n, seconds * offset, seed + index, f=hz * pitch, decay=.016, gain=.18)
        return bars
    if voice == 'shear':
        sweep = np.linspace(hz * 3.1, hz * .92, n)
        edge = dsp.fm(sweep, 1.76, .62, n) * dsp.ad(n, .0015, .035)
        return edge + foley.knock(n, .016, seed, f=hz * 1.33, decay=.009, gain=.23)
    if voice == 'wyrm-breath':
        growl = foley.creak(n, np.linspace(57, 106, n), seed,
                           formants=(hz * 1.67, hz * 3.61, hz * 8.1), q=2.4, roughness=.54)
        wind = foley.whoosh(n, 0, seconds * .36, seconds * .89, seed + 1,
                            f_lo=315, f_hi=1900, q=1.16, flutter=.27, flutter_rate=19)
        return wind + growl * .42 * dsp.swell(n, .009, seconds * .42, seconds * .90)
    if voice == 'wyrm-bite':
        snap = foley.wood_snap(n, 0, seed, f0=hz * 2.7, size=1.17)
        jaw = foley.thump(n, .009, hz * .82, seed + 1, drop=1.58, decay=.076, harmonics=.62, click=.08)
        return snap + jaw * .73 + foley.gravel(n, 170, seed + 2, at=.022, until=.10) * .21
    if voice == 'forge-lock':
        plates = ((0, .85, .8), (.023, 1.17, .42), (.051, 1.46, .53))
        return sum(foley.metal(n, at, hz * pitch, seed + index, decay=.058, gain=gain)
                   for index, (at, pitch, gain) in enumerate(plates))
    if voice == 'forge-quench':
        steam = foley.whoosh(n, 0, seconds * .25, seconds * .83, seed,
                            f_lo=650, f_hi=2800, q=.78, flutter=.12, flutter_rate=27)
        filings = foley.crumple(n, 360, seed + 1, lo=970, hi=3600, grain=.0017, until=seconds * .7)
        return steam + filings * .38 * dsp.expdecay(n, .085)
    if voice in ('air', 'hiss', 'hush'):
        lo, hi = {'air': (740, 3950), 'hiss': (880, 3000), 'hush': (290, 1650)}[voice]
        return foley.whoosh(n, 0, seconds * .21, seconds * .8, seed, f_lo=lo, f_hi=hi, q=.74)
    storm = storm_texture(voice, n, hz, seed)
    if storm is not None:
        return storm
    raise ValueError('Unknown foley voice ' + voice)
