#!/usr/bin/env python3
"""Generates the base game's landmarks of South-East Asia.

    python3 Tools/assets/landmarks_south_east_asia.py [--list]

core.landmarks-south-east-asia: unique landmarks that stand for real structures in Malaysia, Singapore, Myanmar, Thailand,
Cambodia, Vietnam, Laos, Indonesia, the Philippines and Timor-Leste, each placeable once per map ([landmark] unique) and
carrying its real-world position ([location]), so a map made from that place puts it where it stands. See docs/ASSETS.md,
"Landmarks, real-world location and broadcasting", and docs/LANDMARKS_WORLD.md for the backlog (entries 177, 179, 181, 182, 183,
185, 186, 188, 282 to 285, 287, 290, 291, 293 and 294). One pack for the region, one generator, built as
landmarks_north_europe.py is; the models are original and stylised, true to the scale of the figures below, never traced from
drawings or photographs.

Figures and where they come from: Wikidata (read through its SPARQL endpoint on 8 December 2026) and OpenStreetMap (the objects
named below, read through the OSM API on 8 December 2026; those of Angkor Wat and every entry after it on 23 December 2026;
"building:part" heights are the mappers' 3D tagging). Geometry (lengths, outlines, positions) is OSM's and heights are
Wikidata's; where Wikidata has no height, OSM's is kept and said to be. A figure marked "estimated" is in neither and is a
guess; everything "stylised" is shape, not measure. Names are the usual English ones (OSM's name:en or Wikidata's English
label); the native-script names wait for the assets' translations (#821).

- Petronas Towers, Kuala Lumpur (1999; rights: see below). Wikidata Q83063: 1 483 ft (452 m). OSM: way 279944536 (the towers'
  outline at the ground, "Menara Berkembar Petronas") and the building:part ways of each tower (Tower 1, ways 137396348 to
  137396383; Tower 2, ways 137331252 to 137331265): a 58 m plan to 240 m, then set-backs to 53.9 m (295 m), 48.3 m (325 m, the
  83rd level), 38.4 m (355 m), 25.7 m (370 m), 16 m (380 m), 11.7 m (390 m), 7.3 m (400 m), 5.2 m (410 m) and the pinnacle, 1.9 m,
  to 452 m. The towers' centres are 107.1 m apart on a line bearing 49.33 degrees; each has a round annex on its north-west side
  (parts 22.8 m across to 185 m and 21 m to 175 m, 43 m and 30 m off the line) and the skybridge between them is the part from 170
  to 180 m (ways 137396365). The origin is the middle between the two towers' centres; +Z faces bearing 139.33 (away from the
  annexes). Symmetric about the plane between the towers, so the mirror changes nothing. Stylised: the eight-pointed plans (two
  squares turned 45 degrees, the notches filled to 0.8 of the points' radius) up to the 38.4 m tier, round tiers above, the
  annexes' crowns, the skybridge's section (6 m wide, 5 m deep) and its two-legged support, the pinnacle's rings. RIGHTS: César
  Pelli's design (he died in 2019); the model is a stylised mass from the published overall dimensions and the OSM tiers, plain
  steel and glass, not a replica; the owner must do the rights check before release.
- Shwedagon Pagoda, Yangon (Wikidata Q464535: 112 m). OSM: way 117379705 (the stupa, "square plinth" part 779515064, 115.3 by
  113.3 m, 20.11 ft = 6.13 m high, its centre the origin) and its building:part ways: the terraces (539300472, 66.2 m, to 62.4 ft
  = 19.02 m), the octagonal dais (539300473, 46 m, to 88.2 ft = 26.88 m), the circular bands (539300474, 42.5 m, from 26.88 m
  tapering to 51 m), the bell (539300475, 31.8 m, from 32 m tapering to 70 m), an ornamental band (782742026, 23 m, 42 to 47 m)
  and the double lotus (539300479, 7.4 m, 60 to 70 m). Laid out on the cardinal axes (its four stairways, OSM ways 117455415 and
  1554351426 to 1554351428, run north, east, south and west): heading 0, symmetric. Estimated: everything above 70 m (the
  banana bud to 100 m, the hti umbrella to 109.5 m, the vane and the orb to the 112 m), the bell's curve inside the tagged
  envelope, the small stupas round the terrace (eight, after OSM's ways 444470092 to 444470111, 34.55 ft = 10.5 m, drawn at
  the terrace's corners and mid-sides, not at their mapped places).
- Wat Arun, Bangkok (Wikidata Q724970, 1656; no height). OSM: way 23481741 (the temple's grounds, opening_hours Mo-Su
  08:30-18:00), the central prang's base (building:part 1020893594, a square 66.9 m a side, its sides facing bearings 71.3,
  161.3, 251.3 and 341.3; its centre is the origin) and the four satellite prangs (ways 1148151954 to 1148151957, 9.3 m square,
  29.5 to 29.9 m from the centre on the diagonals). Heading 71.3: the front towards the Chao Phraya, east. Symmetric four ways,
  no mirror. Estimated: the central prang's height (72 m: no source here gives it; docs/LANDMARKS_WORLD.md has "?"), the
  satellite prangs' height (30 m), the base's two terraces (6 m and 14 m), the prangs' profiles (stylised: a square stepped body,
  a corncob tower of rings, a spire).
- Long Biên Bridge, Hanoi (1902). Wikidata Q2670019: 1 680 m long (not used: the length is OSM's), height 13.5 m (Wikidata does not say what it measures: taken
  as the rails' level above the river, which is an interpretation). OSM: way 874082896 (the bridge's outline, man_made=bridge,
  bridge:structure=truss), and every way on it, read end to end: the railway (ways 28366870, 1 690.5 m, and 702874832, 40.1 m
  at the west end: railway=rail, gauge 1000, electrified=no, one track, maxspeed 80 and 60 on the short way), two roads
  (highway=residential, lanes=1, oneway=yes, motorcar=no, hgv=no, motorcycle=yes, maxheight 3.2, lit=yes, surface concrete):
  way 452316545 eastbound, 3.4 m north of the rails, from 0 to 1 690.5 m, and ways 163049860 and 1576542464 westbound, 3.2 m
  south of them, from 1 690.5 m to -40 m; and two footways (footway=sidewalk), way 1525696394 north (0.9 to 1 691 m) and way
  1529278940 south (-39.5 to 1 691.5 m). Chainage is measured from the start of way 28366870 (21.0402192, 105.8506891) along
  the railway's line, bearing 67.23 degrees; the outline runs from -40.1 to 1 690.6 m (1 730.7 m, against Wikidata's 1 680 m)
  and is 12 m wide, except its westernmost 40 m, which carry only the railway, the westbound road and the south footway (the
  outline there is 7.5 m wide, from 1.5 m north of the rails): the eastbound road and the north footway come onto the bridge
  at chainage 0. So the decks: the railway (one metre-gauge track, not electrified, 80 km/h) in the middle from end to end, a
  one-lane one-way road each side of it (eastbound on the north side from chainage 0, westbound on the south side over the whole
  length: traffic keeps left on the bridge) and a footway outside each road. The outline widens at five places (chainage 279 to
  314, 440 to 478, 642 to 677, 839 to 877 and 1 019 to 1 032 m, to 7.0 to 8.7 m from the rails): drawn as platforms beside the
  deck. Those at 279 and 642 m are where vehicles pass each other, 1.2 m wider and about 400 m apart, made when the footways gave way to
  the roads in 1923 and 1924 (L'Eveil economique de l'Indochine, 23 November 1923, on entreprises-coloniales.fr). The other three (440,
  839 and 1 019 m) lie on or at the girders of 1973, so the bridge of 1902 is drawn without.
  The spans (#1705): 19 on 18 piers and two abutments, 1 682 m (thesaigontimes.vn: 1 682 m, 20 supports; the Genie civil of 1909:
  1 680 m "d'ouverture"; Structurae: 19 cantilever spans, 20 supports; vnexpress.net: steel trusses 1 691 m long, 19 spans, the
  shortest 51.2 m). Their lengths are worked out from aerial pictures (Esri World Imagery): the joints of the trusses still standing
  (chainage 46, 228, 357, 407, 540, 590, 720, 1 081 and 1 495) fit, within 1.5 m, arms of 27.5 m on either side of spans of 75 m
  with 51.2 m hung between, 106.2 m from pier to pier and 78.7 m at the ends: 2 x 78.7 + 9 x 75 + 8 x 106.2 = 1 682.0 m from an
  abutment at chainage -5.1. Every street under the bridge (OSM: chainage -20, 21, 49, 817, 1 552, 1 626 and 1 651) then runs clear of
  the piers.
  Two stages (#1715): the bridge of 1902, and today's, which keeps the landmark's id. Bombs brought spans down in August and December
  1967 and from May to September 1972 (airandspaceforces.com, "Bridge Busting"; en.wikipedia); trains ran again on 4 March 1973
  (vnexpress.net; historicvietnam.com: March 1973; thegioidisan.vn has January). What was lost: spans 9 to 12 and 14 to 17, for which military girders stand in
  (tuoitre.vn, 12 February 2026, after the railway); 6 old spans gave way to 17 girders, and several of those left were cut shorter (the
  company that keeps the bridge, cand.com.vn, 2022); 12.5 spans keep the old shape, 9 on Hanoi's side and 3.5 on Gia Lam's (vnexpress.net,
  2024); the girders are of the type T66 (dtinews.dantri.com.vn, 2025), on new piers with piles (znews.vn). Where each stands is measured on
  aerial pictures (Esri World Imagery, the releases of April 2025, June 2022 and December 2026, where the piers and the joints of the deck
  show; OSM has ten of the new piers, ways 1256432248 to 1256432256 and 1510719490, at the same places): trusses to chainage 758, from
  1 017 to 1 120 and from 1 496 on, and between them 7 and 10 girder spans of 25 to 42 m, 17 in all, as the railway counts them; half the
  double truss at 1 055 m is what "3.5" counts beside the three at the eastern end. Two hung trusses lost a panel and a half (the slope of
  their end posts shows in photographs). The six supports under the western trusses show on the same pictures and in photographs (Wikimedia
  Commons: "ICSongHong02", "Long bien bridge.jpg"); when they were put up was not found. Stylised or estimated: the girders' depth (2.6 m
  below the rails, from a photograph's proportions), their lattice, the piers' shape and width (18 m, OSM and the pictures), the piles, the
  level of their caps, and the colour.
  The trusses' shape and the stone piers (#1715) are measured on two photographs whose focal length is known (Wikimedia Commons: "Cau Long
  Bien vao dem", 2025, 120 mm, and "Long bien bridge.jpg", 2005, 28 mm on a Canon 300D), with the chainages of the piers and joints as
  the scale. From the underside of the bottom chord to the top of the upper one they give 16.6 and 17.5 to 18.4 m over a pier, where the
  chord comes to a point on one post, 12.8 and 13.1 to 13.6 m a panel (15 m) on, 11.8 and 12.5 m in the middle of a 75 m span, 9.0 and
  8.9 m in the middle of an arm, 6.0 and 6.3 m at the joint and 5.8 m along the hung trusses: drawn 17, 13.3, 12.2, 9.1 and 6.6 m (the
  last is 0.8 m more than measured, for the trains under its ties). The web is a Warren truss with a hanger from every upper panel
  point. The piers: a shaft 4.1 m thick and about 9 m across the bridge, on a base 5.4 by 12 m at its rim, both with rounded ends, the
  top of the base sloping up to the shaft. Thickness and levels from the photographs (shaft 4.1 m, rim 5.4 to 5.6 m); the base's 12 m
  from three aerial pictures (April 2025, June 2022, December 2026: the ends show 6.7 and 2.8 m beyond the deck in the two taken aslant
  and none in the third, against the new piers' 9 m half width; within a metre); the shaft's 9 m from the photographs, within a metre.
  The rim is at the river's low water, but 4.4 m under the top at the pier at 692 m ("LongBienBridgeHanoi1"), so also, by assumption, at
  its neighbour on the same island (617 m). The bearings are about 1.1 m high. P. Doumer has the piers 13.5 m above the lowest water
  (entreprises-coloniales.fr).
  Straight; drawn in real-world axes (+X a right angle clockwise from +Z,
  the bearing 67.23) and mirrored for the game, the north side being on the model's left. Estimated or stylised:
  the width of the trusses (two planes 2.3 m either side of the track), the western street span's girders, the abutments, the roads' and footways' widths (2.5 m and
  0.95 m, inside the outline's 12 m) and their level (that of the rails), the lamps every 50 m (OSM: lit).
  The two roads are for motorcycles, bicycles and people on foot only (OSM: motorcar=no, hgv=no, motorcycle=yes): one-lane
  one-way streets whose lane is for motorcycles and bicycles (lane_users, #926).
- Monas (Monumen Nasional), Jakarta (1975; rights: see below). Wikidata Q145151: 137 m. OSM: way 1159084257 (the monument's
  outline with its four stairs, 91.8 m square, axis-aligned: heading 0) and its building:part ways, all about one centre (the
  origin): the base platform (1158719601, 63.5 m, to 6 m), the four stairs (1158462164, 1158713744 to 1158713746, 6 m), the cup
  (the parts 24 m from 6.6 to 14 m, 27.2 m to 15 m, 29.6 m to 16 m, 35.8 m to 17 m, 40.5 m from 17 to 21 m, 18.8 m from 21 to
  23 m), the obelisk (1158742900, 13.1 m at 23 m tapering towards 108 m; its core 1158893328, 7.2 m), the viewing platform
  (1158713753, 13.1 m, 108 to 115 m) and the flame (1174760263, 7.8 m from 115 m; OSM tags its top at 132 m, the OSM outline's
  description gives 132 m too, Wikidata 137 m: the model takes Wikidata's 137 m and draws the flame from 115 to 137 m). Symmetric.
  Stylised: the flame (a gold cone and four tongues). RIGHTS: designer not recorded, finished 1975; the model is a stylised mass
  from the published overall dimensions and the OSM tiers, not a replica; the owner must do the rights check before release.
- Japanese Covered Bridge (Chùa Cầu), Hội An (Wikidata Q1091054: 18 m long; no height, no date). OSM: way 39268284 (highway=
  footway, bridge, covered, surface wood, vehicle=no, layer 1), 18.2 m from its west end to its east end on a bearing of 94.45
  degrees: the heading, its middle the origin; the model is OSM's 18.2 m long (Wikidata's 18 m is not used). Way 631074476
  (building=bridge) is the roof's outline: 6.6 m wide over the bridge (from 4.2 m north of the footway to 2.6 m south of it)
  and, on the north side, the temple, 7.3 by 8.5 m, from 4.2 to 11.5 m north of the footway. The deck: the footway, a path deck
  (core.footpath) from end to end. Ground datum, as the Long Biên. Estimated: the walking level (0.6 m), the eaves (3.4 m) and
  ridge (5.8 m) of the bridge's roof, the temple's hipped roof (to 6.4 m), the two piers in the stream and the abutments (to
  2.5 m below the banks), the posts and the benches. Asymmetric: drawn in real axes and mirrored for the game.
- Pha That Luang, Vientiane (Wikidata Q1059720, 1566; no height in Wikidata or OSM). OSM relation 273288 (amenity=
  place_of_worship, building=yes, opening_hours Mo-Su 8:00-17:00, charge 10 000 LAK): its outer way 41502990 is the cloister,
  100.4 by 95.6 m, its sides square to bearings 76.4 and 166.4 (the heading 76.4; the middle of that rectangle is the origin);
  its inner way 41502991 the courtyard, 83.9 by 79.9 m; its other outer way 41502992 the stupa's base, 57.8 by 59.2 m. The gates
  (OSM barrier=gate nodes 670442298, 670446130, 670446132 and 1133619155) stand in the middle of the four sides. Four-fold
  symmetric. Estimated: the stupa's height (45 m) and every level in it (the base to 3 m, the second terrace to 7 m with 28
  small spires round it, the lotus terrace, the bulb and the four-sided spire), the cloister's walls (4.5 m) and roof (7 m),
  the gates (8 m, gilded roofs to 12 m). Stylised: the shapes.
- Wat Phra Kaew, Bangkok (Wikidata Q1045876, 1785; no height in Wikidata or OSM). OSM: way 230010054 (the grounds, 150 by 148 m
  on its axis, bearing 84.3: the heading; opening_hours 08:30-16:30 daily, the rule that applies to every day); the painted
  gallery (relation 10124, building=roof, artwork_type=mural) round the courtyard of its inner ways 23756301 and 782453394, drawn
  6 m wide outside that courtyard (about the width between the relation's inner and outer ways); the buildings, at their mapped
  centres and turned to their mapped axes: the ordination hall of the Emerald Buddha (way 23482983, 60.3 by 27.6 m), Phra Si
  Rattana Chedi (23482988, 15.8 m across), the Phra Mondop (23482989, 13.5 by 14.3 m), Prasat Phra Thep Bidon (23482990, 32.2
  by 31.7 m), the two golden chedis (229771456 and 229771457, 9 m), the eight prangs east of the gallery (23482991 to
  23482998, 9 m), Ho Phra Nak (23482985), Ho Monthian Tham (23482986) and the Wihan Yot (23482987). The origin is the middle of
  the grounds' outline, moved by the recentring. Seven pieces (#1682), each at its own mapped place: the ordination hall (which has
  the id, the ticket and the Emerald Buddha), the chedi, the mondop, the pantheon with the two golden chedis before it, the gallery
  with its court, the raised terrace, the belfry (way 229771450) and the Ho Phra Khanthararat (229771451), the eight prangs, and
  the three halls to the north. Wikipedia ("Wat Phra Kaew"): the ordination hall, begun in 1783, has blue, yellow and orange
  roofs and forty-eight square columns, its walls gilding and coloured glass, a row of Garudas along its base; the mondop twenty
  square columns, green glass and a square tapering spire; the pantheon, begun in 1855, burnt in 1903 and rebuilt under Rama VI,
  blue-tiled walls and green and orange roofs under a prang; the chedi (1855) gold tiles; the golden chedis a base 8.5 m wide and
  16 m of height; the scripture hall a yellow and orange roof in four levels; the Ho Phra Nak green and orange; the Wihan Yot
  a cross under a crown-shaped spire in porcelain; the belfry an octagonal foot and a mondop's spire in porcelain. The prangs'
  colours from the north to the south are Wikimedia Commons' ("Row of Eight Prangs in Wat Phra Kaew"). No stage before today's: the
  buildings the game can show were there in 1900 (the pantheon's fire and rebuilding are left out). Estimated: every other height
  (the pantheon's prang 42 m, the chedi 40 m, the mondop's spire 30 m, the ordination hall's ridge 28.6 m, the prangs 22 m, the
  halls 13 to 20 m, the belfry 21 m, the gallery 4.4 m to its eaves and 7.4 m to its ridge), the terrace (1.8 m high, its outline
  drawn round what stands on it) and its six flights of steps, the two gates' places in the gallery, the visitors' share of each
  piece. Stylised: the roofs' tiers, the finials, the glass, the paintings (a band of one colour). The yaksha giants and the small
  sema shelters are not drawn. The gallery's east side goes round two of the prangs, as in OSM. The other
  buildings of the Grand Palace are not part of the site. Drawn in real axes and mirrored for the game.
- Cristo Rei of Dili, Timor-Leste (1996; rights: see below). Wikidata Q680813 has no height; OSM node 503791961 (tourism=
  artwork, artwork_type=statue, material=copper, height 27, start_date 1996-10-15) gives 27 m: the model is 27 m high, and the
  node is the origin. The round summit platform round it is OSM way 253623227 (36.4 m across, its centre 9.8 m north-east of
  the node), drawn where it is mapped. The heading (221.72) is an estimate of where the statue faces: towards Dili, the bearing
  to its OSM place node 262310617. Estimated: the plinth (to 2.4 m), the globe (7.2 m across) and the figure's proportions,
  the arms' span (14 m). Drawn in real axes and mirrored for the game. RIGHTS: a 1996 statue; Wikidata records no sculptor
  (OSM's architect tag names Mochamad Syailillah); the model is a plain copper mass from the published overall height, a robed
  figure with its arms out on a globe, with no face or detail, not a replica; the owner must do the rights check before
  release.
- Angkor Wat, Siem Reap (12th century). Wikidata Q43473 has no height; OSM's 62 m (the central tower's top part) is used. The
  temple alone, without its moat, outer enclosure and causeway. OSM: the outer gallery (relation 1535019, the whole temple's
  outline), the second gallery (12094941), the upper gallery (1648455) and their galleries' parts (ways 886790450 to 886790468),
  the central tower (ways 886790444 to 886790447, 888649879 and 888649880: tiers at 23, 35, 39, 47, 53, 58 and 62 m), the four
  corner towers (ways 886790393 to 886790428, to 43 m), the cruciform cloister (888569856), the cruciform terrace before the
  front (642066967) and the libraries (120320892, 120320893, 120324355 and 120324357). Drawn about the central tower, moved by
  the recentring; heading 270.5, the front to the west. The plan is not symmetric (the galleries lie a little north and west of
  the towers, as mapped): drawn in real axes and mirrored for the game. Floors at 4, 11 and 23 m (OSM min_height). Estimated:
  the second level's paving (10 m), the pyramid's steps, the porches, the libraries' levels, the low towers of the second
  gallery's corners (truncated today). Stylised: the towers' ribs, the vaults, the windows and pillars.
- Borobudur, Magelang, Java (about 800). Wikidata Q42798 has no height; OSM's 34 m is used. OSM: relations 22176009 (the foot)
  to 22176014 (the five square terraces) and 22176015 to 22176018 (the round ones), each with its levels (4, 7, 11, 14, 17, 20, 22,
  24 and 26 m), the great stupa (way 888702914) and the 72 small stupas (ways 1582232525 to 1582232769: rings of 32, 24 and 16,
  24.2, 17.0 and 11.5 m from the middle). Drawn concentric about the great stupa, the origin (OSM's rings are up to 3 m off it);
  heading 90, four-fold symmetric. Estimated: the foot's step, the stairs and the gateways, the niches' size; their numbers on
  the five balustrades aim at the known 104, 104, 88, 72 and 64, less those the stairs take. Stylised: no relief is drawn.
- Saigon Notre-Dame Basilica, Ho Chi Minh City (1880; Wikidata Q428129). OSM way 801950766: the outline, 34.2 by 88.9 m, on a
  bearing of 134 (the heading: the front faces south-east). Neither Wikidata nor OSM has a height: the published 36.6 m to the
  top of the brick towers, 57.6 m to the spires and 60.5 m to their crosses are used (vntravellive.com; Wikipedia rounds to
  58 m). Estimated: the nave's walls (20 m) and ridge (26.5 m), the aisles (10.5 m), the apse. Symmetric.
- Ananda Temple, Bagan (1091 in Wikidata, Q485727; 1105 in OSM). No height in Wikidata; OSM's 46 m is used (51 m is often
  published). OSM: way 243007907 (the outline, 87.5 by 86.7 m, its middle the origin) and its parts (ways 781343494 to
  781343520, 783315182 to 783315190 and 781758301 to 781758304): the block 54.7 m square to 10 m, the four halls 24.4 m wide,
  the terraces to 15, 20, 23 and 25 m and the small stupas at their corners. Heading 76.6, one of its four like fronts;
  four-fold symmetric. Stylised: the gilded tower's curve and ribs above 25 m, the gables, the battlements, the windows.
- San Agustin Church, Manila (begun 1571). OSM: way 89571506 (the outline, 30.8 by 69.6 m, height 28, start_date 1586) and its
  parts (ways 829542234, 829542235, 829542240, 1118218045 to 1118218047, 1120479743 to 1120479749, 1120480056 and 1122533695).
  Wikidata Q1306513 has no height and gives 67.14 by 24.93 m: OSM's outline is used. Heading 318.7, the front to the
  north-west. The one tower that stands is on the right of the front as one looks at it: drawn in real axes and mirrored for the
  game. Estimated: the walls' and the eaves' levels, the stump of the other tower (9.5 m). Stylised: the front's columns.
- Rizal Monument, Manila (1908; the sculptor Richard Kissling died in 1919). Wikidata Q7339077 has no height; OSM's 12.7 m (way
  1364955472, the granite obelisk) is used. OSM: relation 18787903 (the base, 6.2 by 6.5 m, its middle the origin), ways 314250669
  and 1364955473 (the parts under the obelisk) and the flagpole (879137748), towards which it faces: heading 241.3. Estimated:
  the pedestal's stages, the figures (a robed Rizal and simple seated groups with no faces), the three stars. The two sides'
  groups differ: drawn in real axes and mirrored for the game.
- Masjid Sultan, Singapore (1932; Wikidata Q1907146, no height). OSM: way 155990076 (the outline, 54.1 by 60.0 m, opening_hours
  Mo-Th and Sa-Su 10:00-12:00 and 14:00-16:00) and its parts (ways 1165450368 to 1165450380, 694102548, 694102549 and 685610171,
  the pinnacles 1165452713 to 1165452740): the two onion domes and the four minarets to 29 m, the walls to 12 m. Heading 113.6,
  the front on Muscat Street. Drawn in real axes and mirrored for the game. Estimated: the small domes, the canopies' and the
  roof's levels. Stylised: the windows, the domes' curve, the dark band of bottle ends under each dome.
- Penang Bridge (1985; rights: see below). Wikidata Q1155649: 13.5 km, with its roads on land; the model is what OSM maps as
  bridge, 7 985 m, in eight pieces that meet end to end. OSM: way 601267471 (the outline), the eastbound carriageway (ways
  336762725, 70 km/h, and from chainage 3 977.6 m 706111877, 80 km/h), the westbound (23108661, 70 km/h), both highway=motorway,
  lanes=3, oneway, and outside each a motorcycle lane (762641599 east, 762641598 west: highway=path, motorcycle=designated,
  bicycle=no, foot=no, lanes=1, oneway). Traffic keeps left: eastbound on the north. The pylons (nodes 5715034381 to 5715034384,
  101 m high) stand 225 m apart, at chainage 2 821 and 3 046 m. Published: 33 m of clearance (Wikipedia), the 225 m span
  (Structurae; Wikipedia's text also has 255 m), side spans of 107.5 m. So four decks: two core.motorway carriageways of three
  lanes and two one-lane one-way roads for motorcycles only (lane_users, #926). The pieces are cut on one smoothed line through
  the carriageways' middle, so the decks of two neighbours meet at the same points and levels; they are 0.11 per cent longer
  than the lengths here (GAME_SCALE), so that they meet to a centimetre or two on the game's map. Estimated: the road's level (8 m
  above the sea, 35.5 m at mid-span, 3 % ramps), the deck's depth (2.5 m), the spans of the viaducts (about 40 m) and their
  piers, the lanes' widths (3.2 and 2.5 m), 12 stays a fan (harp), the lamps every 40 m or so (OSM: lit). The pylons' legs stand
  0.7 m outside OSM's nodes, clear of the motorcycle lanes. Bends: drawn in real axes and mirrored for the game. RIGHTS: built
  in 1985, its designer a firm; the model is a plain structure from the published dimensions and OSM's lines; the owner decides
  whether a rights check is needed before release.
  Two stages (#1682). Opened on 3 August 1985 (to traffic on 14 September) with six lanes on the central span and four on the rest
  (Wikipedia, "Penang Bridge"); the viaducts were widened by a lane and a hard shoulder each way (Structurae, "Widening of the Penang
  Bridge, Malaysia"), the third lane opening on 13 August 2009, for 586 million ringgit (The Nut Graph, 13 August 2009: brought to 2025
  with Malaysia's consumer prices, about 165 million euros). The motorcycle lanes came with the widening (The Star, 1 March 2003, of the plan
  for them). So the stage of 1985 has the same line, spans, levels and pylons; its viaducts are 19.3 m wide with two lanes each way on
  three columns a pier, its main span three each way with a hard shoulder in place of the motorcycle lane. Its carriageways lie where
  today's do, so that roads built up to it stay joined. Sources differ on how far the six lanes ran from the main span: here they
  end with it. Estimated: the narrow deck's width and piers, the lanes' 3.5 m, both building prices.
- Attractions: the hours of Wat Arun, Monas, Pha That Luang, Wat Phra Kaew and Masjid Sultan are OSM's (opening_hours; Masjid
  Sultan's midday break is left out); OSM's capacity:persons (50-100) gives the Cristo Rei's 100; all other hours, every ticket price (in euros, as the game counts) and the other
  capacities are estimates.
"""

import argparse
import math
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import lowpoly  # noqa: E402
from lowpoly import Mesh  # noqa: E402
from landmark_kit import Kit, coord, lerp_table, move, rows  # noqa: E402
from europe_starter import REPO, num, quote  # noqa: E402
import europe_city  # noqa: E402
from track_sleepers import sleepers_z  # noqa: E402

CITY_ASSET_TOML = europe_city.asset_toml
SCRIPT = "landmarks_south_east_asia.py"

lowpoly.MATERIALS.update({
    "gold": (0.82, 0.66, 0.22, 0.6, 0.4),
    "stone_cream": (0.80, 0.75, 0.64, 0.0, 0.95),
    "porcelain": (0.86, 0.84, 0.78, 0.1, 0.5),       # Wat Arun's prangs, clad in shells of porcelain
    "marble_white": (0.88, 0.87, 0.84, 0.0, 0.6),
    "bridge_grey": (0.36, 0.38, 0.40, 0.5, 0.6),     # the Long Bien's steel trusses
    "bridge_rust": (0.33, 0.25, 0.20, 0.3, 0.85),    # and what a century has left of their paint
    "roof_orange": (0.78, 0.36, 0.12, 0.1, 0.5),     # Wat Phra Kaew's glazed roof tiles
    "roof_green": (0.16, 0.42, 0.26, 0.1, 0.5),
    "roof_blue": (0.12, 0.22, 0.44, 0.1, 0.5),
    "roof_yellow": (0.86, 0.62, 0.16, 0.1, 0.5),
    "glass_gold": (0.62, 0.45, 0.20, 0.4, 0.4),      # its walls: gilding and coloured glass
    "glass_blue": (0.24, 0.34, 0.56, 0.3, 0.35),
    "glass_green": (0.17, 0.40, 0.31, 0.3, 0.35),
    "tile_blue": (0.42, 0.55, 0.68, 0.1, 0.45),      # the pantheon's glazed walls
    "mural": (0.46, 0.40, 0.33, 0.0, 0.9),           # the gallery's paintings, seen from afar
    "porcelain_blue": (0.42, 0.52, 0.70, 0.1, 0.5),  # the eight prangs
    "porcelain_pink": (0.80, 0.58, 0.58, 0.1, 0.5),
    "porcelain_green": (0.50, 0.65, 0.50, 0.1, 0.5),
    "porcelain_purple": (0.50, 0.42, 0.58, 0.1, 0.5),
    "porcelain_sky": (0.60, 0.72, 0.80, 0.1, 0.5),
    "porcelain_red": (0.62, 0.36, 0.28, 0.1, 0.5),
    "porcelain_yellow": (0.84, 0.74, 0.44, 0.1, 0.5),
    "copper": (0.62, 0.40, 0.26, 0.7, 0.45),         # the Cristo Rei of Dili
    "sandstone": (0.52, 0.48, 0.41, 0.0, 0.95),      # Angkor Wat, weathered
    "sandstone_dark": (0.40, 0.37, 0.32, 0.0, 0.95),
    "stone_shadow": (0.17, 0.16, 0.15, 0.0, 1.0),    # doorways and lattices
    "andesite": (0.45, 0.43, 0.40, 0.0, 0.95),       # Borobudur
    "andesite_dark": (0.34, 0.33, 0.31, 0.0, 0.95),
    "gold_dark": (0.60, 0.46, 0.14, 0.6, 0.5),       # the shadows of the Ananda's gilded tower
    "render_stone": (0.76, 0.70, 0.58, 0.0, 0.9),    # San Agustin
    "roof_tile": (0.50, 0.27, 0.20, 0.0, 0.85),
    "granite": (0.64, 0.62, 0.59, 0.0, 0.8),         # the Rizal Monument
    "granite_dark": (0.48, 0.46, 0.44, 0.0, 0.8),
    "bronze": (0.26, 0.20, 0.13, 0.7, 0.5),
    "mosque_cream": (0.90, 0.85, 0.72, 0.0, 0.85),   # Masjid Sultan
    "mosque_trim": (0.96, 0.94, 0.88, 0.0, 0.7),
    "mosque_roof": (0.58, 0.66, 0.55, 0.3, 0.6),
    "bottle_band": (0.12, 0.10, 0.07, 0.2, 0.3),     # the glass bottle ends round its domes' feet
})

PACK_ID = "core.landmarks-south-east-asia"
PACK = dict(
    name="Landmarks of South-East Asia",
    description="Unique landmarks of Malaysia, Singapore, Myanmar, Thailand, Cambodia, Vietnam, Laos, Indonesia, the Philippines and Timor-Leste at true scale, each placed where it stands when a map is made from its real place.",
    comment="Unique landmarks of South-East Asia, placed once per map, at their real place on real maps.",
    category='"buildings"',
    assets=[],
)

LIGHTS = {}
EXTRA = {}
SHIFTS = {}
KIT = Kit(LIGHTS, SHIFTS)
beacon, finish, origin_at, to_game_axes = KIT.beacon, KIT.finish, KIT.origin_at, KIT.to_game_axes
EARTH_R = 6371000.0
PER_DEGREE = math.pi / 180 * EARTH_R
REPLICA = " The model is a stylised mass from the published overall dimensions, not a replica."


def landmark(id, name, description, real_name, location, broadcast=None, structure=None, storeys=1, jobs=0,
             basement_levels=0, depth_m=8.0):
    def wrap(fn):
        PACK["assets"].append(dict(
            id=id, name=name, description=description, type="landmark", zones=[], storeys=storeys,
            households=0, jobs=jobs, visitors=0, basement_levels=basement_levels, depth_m=depth_m,
            footing=None, icon="landmark", centred=False, recentre=False, build=fn,
            real_name=real_name, location=location, broadcast=broadcast, structure=structure))
        return fn
    return wrap


def lamp_light(light_id, x, y, z):
    LIGHTS.setdefault(light_id, []).append(("warm", round(x, 2) + 0.0, round(y, 2), round(z, 2) + 0.0))


def attraction(asset_id, kind, capacity, open_h, close_h, days, ticket, stay, outdoor):
    EXTRA[asset_id] = EXTRA.get(asset_id, "") + "\n".join([
        "[attraction]",
        f'kind = "{kind}"',
        'points = "auto"',
        f"capacity = {capacity}",
        f"open = {num(open_h)}",
        f"close = {num(close_h)}",
        f'days = "{days}"',
        f"ticket = {num(ticket)}",
        f"stay = {stay}",
        f"outdoor = {'true' if outdoor else 'false'}",
        "",
    ])


# ---- places on the globe ------------------------------------------------------------------------------------------

def offset(a, b):
    """East and north metres from point a to point b (degrees), by the same projection."""
    return ((b[1] - a[1]) * PER_DEGREE * math.cos(math.radians(a[0])), (b[0] - a[0]) * PER_DEGREE)


def bearing(a, b):
    e, n = offset(a, b)
    return math.degrees(math.atan2(e, n)) % 360.0


def distance(a, b):
    return math.hypot(*offset(a, b))


def along(a, b, s):
    """The point s metres from a towards b."""
    e, n = offset(a, b)
    d = math.hypot(e, n)
    return move(a[0], a[1], e / d * s, n / d * s)


def local(origin, heading, p):
    """Real-world model axes (x to the right of the heading, z along it) of the point p about origin."""
    e, n = offset(origin, p)
    h = math.radians(heading)
    return (e * math.cos(h) - n * math.sin(h), e * math.sin(h) + n * math.cos(h))


# ---- real axes and the game's -------------------------------------------------------------------------------------

def game_point(light_id, x, y, z):
    """A point drawn in real axes, in the finished model's axes (mirrored and recentred)."""
    sx, sz = SHIFTS[light_id]
    return (round(-x - sx, 3) + 0.0, round(y, 3), round(z - sz, 3) + 0.0)


# ---- shapes ---------------------------------------------------------------------------------------------------------

def ring_prism(m, mat, cx, cz, pts, y0, y1):
    """A prism over a polygon that is star-shaped about (cx, cz): points [(x, z)] in order round it."""
    n = len(pts)
    centre = (cx, (y0 + y1) / 2, cz)
    for i in range(n):
        (xa, za), (xb, zb) = pts[i], pts[(i + 1) % n]
        m.face(mat, [(xa, y0, za), (xb, y0, zb), (xb, y1, zb), (xa, y1, za)], centre)
        m.face(mat, [(cx, y1, cz), (xa, y1, za), (xb, y1, zb)], centre)
        m.face(mat, [(cx, y0, cz), (xa, y0, za), (xb, y0, zb)], centre)


def star(cx, cz, r, rot=0.0, inner=0.8):
    """The eight-pointed plan: 16 corners, the points at r, the notches at inner * r."""
    out = []
    for k in range(16):
        a = math.radians(rot + 22.5 * k)
        rr = r if k % 2 == 0 else r * inner
        out.append((cx + rr * math.sin(a), cz + rr * math.cos(a)))
    return out


def square(cx, cz, half, deg=0.0):
    a = math.radians(deg)
    s, c = math.sin(a), math.cos(a)
    return [(cx + u * c + v * s, cz - u * s + v * c) for u, v in ((-half, -half), (half, -half), (half, half), (-half, half))]


def sq_frustum(m, mat, cx, cz, h0, h1, y0, y1, deg=0.0):
    """A square frustum: half sides h0 at y0 and h1 at y1."""
    b, t = square(cx, cz, h0, deg), square(cx, cz, h1, deg)
    p = [(x, y0, z) for x, z in b] + [(x, y1, z) for x, z in t]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def octagon(cx, cz, r):
    return [(cx + r * math.sin(math.radians(22.5 + 45 * k)), cz + r * math.cos(math.radians(22.5 + 45 * k))) for k in range(8)]


# =============================================================================
# Petronas Towers, Kuala Lumpur (rights: model stylised from published overall dimensions only)
# =============================================================================

PETRONAS_ID = "petronas-towers"
PT_T1 = (3.1576055, 101.7114258)            # OSM building:part centres of Tower 1 and Tower 2
PT_T2 = (3.1582332, 101.7121574)
PT_MID = ((PT_T1[0] + PT_T2[0]) / 2, (PT_T1[1] + PT_T2[1]) / 2)
PT_HEADING = round((bearing(PT_T1, PT_T2) + 90.0) % 360.0, 2)     # 139.33: +Z away from the annexes
PT_H = 452.0
# The tiers (OSM building:part): the plan's width and the top of each tier.
PT_TIERS = [(58.2, 240.0), (53.9, 295.0), (48.3, 325.0), (38.4, 355.0), (25.7, 370.0), (16.0, 380.0), (11.7, 390.0),
            (7.3, 400.0), (5.2, 410.0)]
PT_ANNEX = [((3.1579243, 101.7112046), (3.1584902, 101.7118666), 22.8, 185.0),     # the annexes' parts: centres, width, top
            ((3.1578245, 101.7112715), (3.1584092, 101.7119554), 21.0, 175.0)]
PT_BRIDGE = (170.0, 180.0)


def petronas_tower(m, cx, cz):
    y0 = 0.0
    for k, (w, top) in enumerate(PT_TIERS):
        r = w / 2
        if w >= 38.0:
            ring_prism(m, "steel", cx, cz, star(cx, cz, r), y0, top - 1.2)
            ring_prism(m, "glass", cx, cz, star(cx, cz, r * 0.97), top - 1.2, top)
        else:
            m.frustum("steel", cx, cz, r, r * 0.96, y0, top - 0.8, seg=16)
            m.frustum("glass", cx, cz, r * 0.96, r * 0.9, top - 0.8, top, seg=16)
        y0 = top
    # glazed bands on the main shaft, every 4 levels (stylised)
    for y in range(12, 236, 16):
        ring_prism(m, "glass", cx, cz, star(cx, cz, 29.4), float(y), float(y) + 4.0)
    # the pinnacle, with its rings and a ball
    m.frustum("steel", cx, cz, 0.95, 0.3, 410.0, PT_H - 1.0, seg=8)
    for y in (418.0, 428.0, 438.0):
        m.frustum("steel", cx, cz, 1.6, 1.6, y, y + 1.2, seg=8)
    m.ellipsoid("steel", cx, 422.0, cz, 2.0, 2.0, 2.0, seg=8, rings=4)
    beacon(PETRONAS_ID, m, cx, PT_H - 1.0, cz)
    for dx in (-2.8, 2.8):
        beacon(PETRONAS_ID, m, cx + dx, 409.0, cz)


def petronas_real(m):
    c1 = local(PT_MID, PT_HEADING, PT_T1)
    c2 = local(PT_MID, PT_HEADING, PT_T2)
    for c in (c1, c2):
        petronas_tower(m, c[0], c[1])
    for (p1, p2, w, top) in PT_ANNEX:
        for p in (p1, p2):
            x, z = local(PT_MID, PT_HEADING, p)
            m.frustum("steel", x, z, w / 2, w / 2 * 0.95, 0.0, top - 6.0, seg=16)
            m.frustum("glass", x, z, w / 2 * 0.95, w / 2 * 0.7, top - 6.0, top, seg=16)
    # the skybridge between the towers' faces, and its two legs to the towers lower down (stylised)
    y0, y1 = PT_BRIDGE
    za = (c1[1] + c2[1]) / 2
    xa, xb = sorted((c1[0], c2[0]))
    m.box("steel", xa + 20.0, xb - 20.0, y0, y1 - 5.0, za - 3.0, za + 3.0)
    m.box("glass", xa + 20.0, xb - 20.0, y1 - 5.0, y1, za - 3.0, za + 3.0)
    xm = (xa + xb) / 2
    for s in (-1, 1):
        m.beam("steel", (xm + s * 4.0, y0, za), (xm + s * 28.0, 120.0, za), 1.6)


def petronas_build(m):
    petronas_real(m)
    finish(m, PETRONAS_ID)


PT_LAT, PT_LON = origin_at(petronas_build, PETRONAS_ID, PT_MID[0], PT_MID[1], PT_HEADING)


@landmark(
    PETRONAS_ID, "Petronas Towers",
    "Kuala Lumpur's twin office towers, finished in 1999, 452 m to the tops of their pinnacles: two steel and glass towers on "
    "eight-pointed plans that step in as they rise, each with a round annex, joined by a skybridge between 170 and 180 m." + REPLICA,
    "Petronas Towers",
    dict(latitude=PT_LAT, longitude=PT_LON, heading_deg=PT_HEADING, osm="way/279944536"),
    storeys=83, jobs=10000, basement_levels=5, depth_m=20.0)
def petronas(m):
    petronas_build(m)


# The skybridge and the observation deck: hours, ticket (in euros) and capacity are estimates.
attraction(PETRONAS_ID, "landmark", 1500, 9, 21, "tue-sun", 20, 60, False)


# =============================================================================
# Shwedagon Pagoda, Yangon
# =============================================================================

SHWE_ID = "shwedagon-pagoda"
SH_LAT, SH_LON = 16.7983376, 96.1496009      # the centre of the square plinth (OSM 779515064)
SH_H = 112.0                                 # Wikidata
FT = 0.3048
SH_PLINTH = (115.3 / 2, 113.3 / 2, 20.11 * FT)
SH_TERRACE = (66.2 / 2, 62.4 * FT)
SH_DAIS = (46.0 / 2, 88.2 * FT)


def shwedagon_real(m):
    hx, hz, y1 = SH_PLINTH
    m.box("concrete_light", -hx, hx, 0.0, y1, -hz, hz)
    m.box("paving", -hx + 1.0, hx - 1.0, y1, y1 + 0.1, -hz + 1.0, hz - 1.0)
    # the terraces: three square steps, gold, from the plinth to 19 m
    ht, top = SH_TERRACE
    for k in range(3):
        a, b = y1 + (top - y1) * k / 3, y1 + (top - y1) * (k + 1) / 3
        h = ht - 3.0 * k
        sq_frustum(m, "gold", 0.0, 0.0, h, h - 0.8, a, b)
    # the octagonal dais
    ring_prism(m, "gold", 0.0, 0.0, octagon(0.0, 0.0, SH_DAIS[0] / math.cos(math.radians(22.5))), top, SH_DAIS[1])
    # the circular bands (kyi-wun): rings stepping in from 42.5 m to the bell's foot
    y = SH_DAIS[1]
    for k, r in enumerate((21.25, 20.2, 19.1, 18.0, 17.0)):
        m.frustum("gold", 0.0, 0.0, r, r - 0.6, y, y + 1.0, seg=24)
        y += 1.0
    # the bell: a convex curve inside the tagged envelope (31.8 m at 32 m, a point at 70 m), from the bands
    prof = [(y, 16.5), (34.0, 15.9), (40.0, 15.0), (46.0, 13.2), (52.0, 10.6), (57.0, 7.6), (60.0, 5.2)]
    for (ya, ra), (yb, rb) in zip(prof, prof[1:]):
        m.frustum("gold", 0.0, 0.0, ra, rb, ya, yb, seg=24)
    m.frustum("gold", 0.0, 0.0, 11.6, 11.6, 42.0, 47.0, seg=24)        # the ornamental band (OSM: 23 m, 42 to 47 m)
    # the double lotus, 7.4 m, to 70 m
    m.frustum("gold", 0.0, 0.0, 3.7, 4.4, 60.0, 64.0, seg=16)
    m.frustum("gold", 0.0, 0.0, 3.0, 3.7, 64.0, 66.0, seg=16)
    m.frustum("gold", 0.0, 0.0, 3.0, 3.7, 66.0, 70.0, seg=16)
    # the banana bud, the hti umbrella, the vane and the orb (estimated)
    m.frustum("gold", 0.0, 0.0, 3.2, 0.7, 70.0, 100.0, seg=16)
    for k, (a, b, r) in enumerate(((100.0, 102.0, 1.8), (102.0, 104.0, 1.5), (104.0, 106.0, 1.2), (106.0, 108.0, 0.9),
                                    (108.0, 109.5, 0.6))):
        m.frustum("gold", 0.0, 0.0, r, r * 0.6, a, b, seg=12)
    m.box("gold", -0.08, 0.08, 109.5, 110.6, -0.9, 0.9)               # the vane
    m.ellipsoid("gold", 0.0, 111.3, 0.0, 0.7, 0.7, 0.7, seg=8, rings=4)
    m.frustum("gold", 0.0, 0.0, 0.08, 0.0, 111.8, SH_H, seg=4)
    beacon(SHWE_ID, m, 0.0, 104.0, 1.6)
    # eight small stupas on the plinth round the terraces (stylised: OSM maps many, 10.5 m high)
    for k in range(8):
        a = math.radians(45.0 * k)
        r = 40.0 if k % 2 else 44.0
        x, z = r * math.sin(a), r * math.cos(a)
        sq_frustum(m, "gold", x, z, 2.2, 2.0, y1, y1 + 2.5)
        m.frustum("gold", x, z, 1.8, 0.1, y1 + 2.5, 10.5 + y1, seg=8)
    # the four stairways' roofs, cardinal, at the plinth's edge
    for k in range(4):
        a = math.radians(90.0 * k)
        x, z = (hx + 4.0) * math.sin(a), (hz + 4.0) * math.cos(a)
        w, d = (8.0, 10.0) if k % 2 == 0 else (10.0, 8.0)
        m.cbox("roof_red", x, z, w, d, 0.0, y1)


def shwedagon_build(m):
    shwedagon_real(m)
    finish(m, SHWE_ID)


SH_LAT2, SH_LON2 = origin_at(shwedagon_build, SHWE_ID, SH_LAT, SH_LON, 0.0)


@landmark(
    SHWE_ID, "Shwedagon Pagoda",
    "Yangon's great Buddhist stupa on its hill, 112 m high: a gilded bell rising from a square plinth 115 m across, "
    "terraces and an octagonal dais, crowned by a double lotus, a slender banana bud and a jewelled umbrella, the hti, with small "
    "stupas and shrines round it. Covered stairways climb to it from the four points of the compass.",
    "Shwedagon Pagoda",
    dict(latitude=SH_LAT2, longitude=SH_LON2, heading_deg=0.0, osm="way/117379705"),
    storeys=1, jobs=150, basement_levels=0, depth_m=4.0)
def shwedagon(m):
    shwedagon_build(m)


# Open to visitors from early morning till late (hours, ticket in euros and capacity are estimates).
attraction(SHWE_ID, "landmark", 10000, 4, 22, "daily", 8, 90, True)


# =============================================================================
# Wat Arun, Bangkok
# =============================================================================

ARUN_ID = "wat-arun"
WA_LAT, WA_LON = 13.7436944, 100.4889019     # the centre of the central prang's base (OSM 1020893594)
WA_HEADING = 71.3                            # its sides face 71.3, 161.3, 251.3 and 341.3; the front to the river (east)
WA_BASE = 66.9 / 2
WA_H = 72.0                                  # estimated
WA_SAT_H = 30.0                              # estimated
WA_SATS = [(13.7438142, 100.4886540), (13.7439317, 100.4890234), (13.7435761, 100.4891471), (13.7434553, 100.4887817)]


def prang(m, cx, cz, half, h, mat="porcelain"):
    """A Khmer-style prang: a square stepped body, a tower of rings narrowing to a rounded top, and a spire (stylised)."""
    y = 0.0
    body = h * 0.32
    for k in range(4):                                  # the stepped body
        a, b = body * k / 4, body * (k + 1) / 4
        hh = half * (1.0 - 0.12 * k)
        sq_frustum(m, mat, cx, cz, hh, hh * 0.95, a, b)
        m.box("concrete_light", cx - hh * 0.98, cx + hh * 0.98, b - 0.15 * h / 40, b, cz - hh * 0.98, cz + hh * 0.98)
    y = body
    r = half * 0.62
    tower = h * 0.5
    n = 7
    for k in range(n):                                  # the corncob tower: rings narrowing, each with a waist
        a = y + tower * k / n
        b = y + tower * (k + 1) / n
        rk = r * (1.0 - 0.5 * (k / n) ** 1.6)
        rn = r * (1.0 - 0.5 * ((k + 1) / n) ** 1.6)
        m.frustum(mat, cx, cz, rk, rn * 1.04, a, a + (b - a) * 0.7, seg=12)
        m.frustum("concrete_light", cx, cz, rn * 1.04, rn * 0.9, a + (b - a) * 0.7, b, seg=12)
    y += tower
    m.frustum(mat, cx, cz, r * 0.5, r * 0.25, y, y + h * 0.06, seg=12)
    m.frustum("gold", cx, cz, r * 0.12, 0.0, y + h * 0.06, h, seg=8)


def wat_arun_real(m):
    # the base: two terraces with stairs up the middle of each side (estimated levels)
    sq_frustum(m, "concrete_light", 0.0, 0.0, WA_BASE, WA_BASE - 1.0, 0.0, 6.0)
    sq_frustum(m, "porcelain", 0.0, 0.0, 16.0, 15.0, 6.0, 14.0)          # inside the satellite prangs
    for k in range(4):
        a = math.radians(90.0 * k)
        ux, uz = math.sin(a), math.cos(a)
        for (r0, r1, y0, y1) in ((WA_BASE + 4.0, WA_BASE - 1.0, 0.0, 6.0), (23.0, 15.5, 6.0, 14.0)):
            p = []
            wx, wz = uz * 2.5, -ux * 2.5
            for rr, yy in ((r0, y0), (r1, y1)):
                p += [(ux * rr - wx, yy, uz * rr - wz), (ux * rr + wx, yy, uz * rr + wz)]
            q = p + [(ux * r1 - wx, y0, uz * r1 - wz), (ux * r1 + wx, y0, uz * r1 + wz)]
            m.solid("concrete", q, [(0, 1, 3, 2), (0, 1, 5, 4), (2, 3, 5, 4), (0, 2, 4), (1, 3, 5)])
    # the central prang on the upper terrace
    prang(m, 0.0, 0.0, 15.0, WA_H)
    # the four satellite prangs at their mapped places, on the lower terrace
    for p in WA_SATS:
        x, z = local((WA_LAT, WA_LON), WA_HEADING, p)
        prang(m, x, z, 4.65, WA_SAT_H)


def wat_arun_build(m):
    wat_arun_real(m)
    finish(m, ARUN_ID)


WA_LAT2, WA_LON2 = origin_at(wat_arun_build, ARUN_ID, WA_LAT, WA_LON, WA_HEADING)


@landmark(
    ARUN_ID, "Wat Arun",
    "The Temple of Dawn on the west bank of the Chao Phraya in Bangkok, founded in the 17th century: a central prang, a "
    "steep terraced tower in the Khmer style, on a square base 67 m across with four smaller prangs at its corners.",
    "Wat Arun",
    dict(latitude=WA_LAT2, longitude=WA_LON2, heading_deg=WA_HEADING, osm="way/1020893594"),
    storeys=1, jobs=60, basement_levels=0, depth_m=4.0)
def wat_arun(m):
    wat_arun_build(m)


# OSM opening_hours Mo-Su 08:30-18:00; ticket (in euros) and capacity are estimates.
attraction(ARUN_ID, "landmark", 6000, 8.5, 18, "daily", 3, 60, True)


# =============================================================================
# Long Biên Bridge, Hanoi
# =============================================================================

LB_ID = "long-bien-bridge"                   # as it stands since 1973
LB_1902_ID = LB_ID + "-1902"                 # as it was built
LB_A = (21.0402192, 105.8506891)             # the start of the railway's way 28366870: chainage 0
LB_B = (21.0461032, 105.8657089)             # its end, chainage 1 690.5
LB_HEADING = round(bearing(LB_A, LB_B), 2)   # 67.23, west (Hoan Kiem) to east (Gia Lam)
LB_T0, LB_T1 = -40.1, 1690.6                 # the outline's ends on the line
LB_TM = (LB_T0 + LB_T1) / 2
LB_SOUTH0 = 0.0                              # the eastbound road and the north footway start here
LB_RAIL = 13.5                               # top of the rails above the river: Wikidata's height (interpretation)
LB_FLOOR = LB_RAIL - 1.5                     # underside of the floor and the trusses' bottom chord
LB_TRUSS_X = 2.3
LB_ROAD = (2.55, 5.05)                       # each road's inner and outer edge from the rails
LB_EDGE = 6.0                                # the outline's half-width
LB_ROAD_X = (LB_ROAD[0] + LB_ROAD[1]) / 2
LB_PATH_X = (LB_ROAD[1] + LB_EDGE) / 2
LB_WIDE = [(279.1, 314.3, 7.3), (642.0, 677.2, 7.3)]
# The cantilever spans (#1705): 27.5 m arms on either side of spans of 75 m, and 51.2 m trusses hung between the arms: 19 spans on
# 18 piers and two abutments, 1 682 m.
LB_ANCHOR, LB_ARM, LB_HUNG = 75.0, 27.5, 51.2
LB_SPANS = [LB_HUNG + LB_ARM] + [LB_ANCHOR, 2 * LB_ARM + LB_HUNG] * 8 + [LB_ANCHOR, LB_ARM + LB_HUNG]
LB_WEST = -5.1                               # the western abutment (measured on aerial pictures by the trusses' joints)
LB_PIERS = [round(LB_WEST + math.fsum(LB_SPANS[:k]), 2) for k in range(len(LB_SPANS) + 1)]
LB_EAST = LB_PIERS[-1]
# The top chord's panel points: how far from the pier and how high above the rails. It comes to a point over the pier and falls
# along the arm to the hung truss, and to the middle of the 75 m span, which has five panels.
LB_TOP, LB_HUNG_TOP = 15.2, 4.8
LB_ARM_TOP = [(LB_ARM / 2, 7.3), (LB_ARM, LB_HUNG_TOP)]
LB_ANCHOR_TOP = [(15.0, 11.5), (30.0, 10.4), (45.0, 10.4), (60.0, 11.5)]
# The stone piers: half their size across and along the bridge at the shaft's top and foot, at the rim of the base and under it. The rim
# lies at the river's low water, and higher at the two piers on the island in the river.
LB_SHAFT_TOP, LB_SHAFT_FOOT, LB_RIM, LB_BASE = (4.4, 1.95), (4.5, 2.05), (6.0, 2.7), (5.75, 2.5)
LB_RIM_Y, LB_RIM_HIGH, LB_HIGH = 0.3, 6.5, (LB_PIERS[7], LB_PIERS[8])


# The bridge since 1973 (#1715). The trusses that still stand, in three stretches: the first and the last panel point left, and the feet
# of the sloping posts that end them. They reach from the west to a hung truss that lost its last panel and a half, then come the pier at
# 1 055 m with one arm on each side and a hung truss cut alike, and the stretch from the joint at 1 496 m to the east.
LB_CUT_TOP, LB_CUT = LB_HUNG * 4 / 6, LB_HUNG * 4.5 / 6      # what is left of a cut hung truss, along its top and down to its foot
LB_STANDING = [
    (None, LB_PIERS[8] + LB_ARM + LB_CUT_TOP, None, round(LB_PIERS[8] + LB_ARM + LB_CUT, 1)),
    (LB_PIERS[12] - 30.0, LB_PIERS[12] + LB_ARM + LB_CUT_TOP, round(LB_PIERS[12] - 37.5, 1), round(LB_PIERS[12] + LB_ARM + LB_CUT, 1)),
    (round(LB_PIERS[16] + LB_ARM + LB_HUNG, 1), None, None, None)]
# Between them 17 low girders, on the old piers and on new ones between them.
LB_GIRDERS = [
    [LB_STANDING[0][3], LB_PIERS[9], 835.9, LB_PIERS[10], 915.2, 940.5, LB_PIERS[11], LB_STANDING[1][2]],
    [LB_STANDING[1][3], LB_PIERS[13], 1199.7, LB_PIERS[14], 1272.0, 1307.7, LB_PIERS[15], 1380.0, LB_PIERS[16], 1457.5, LB_STANDING[2][0]]]
LB_GIRDER = LB_RAIL - 2.6                    # the girders' underside
LB_ROAD_GIRDER = (LB_PIERS[5], 473.5)        # here the trusses stand, but the roads beside them lie on girders too
# The supports put up since 1967: chainage, half length along the bridge, and kind: a wall on a cap on "piles", a wall on a wide foot
# ("block"), a "wall" on dry land, or a frame of "steel" posts under a truss. LB_ACROSS: half the width of each across the bridge.
LB_NEW = [
    (408.5, 3.6, "block"), (473.5, 3.6, "block"), (538.5, 2.4, "steel"), (589.7, 2.4, "steel"), (654.7, 2.4, "steel"), (719.7, 2.4, "steel"),
    (758.1, 2.4, "wall"), (835.9, 2.4, "wall"), (915.2, 2.7, "piles"), (940.5, 2.7, "piles"), (1017.8, 2.7, "piles"), (1096.1, 2.7, "piles"),
    (1121.0, 2.7, "piles"), (1199.7, 3.8, "block"), (1272.0, 2.7, "block"), (1307.7, 2.7, "block"), (1380.0, 2.7, "piles"),
    (1457.5, 3.7, "block"), (1495.7, 2.7, "block")]
LB_ACROSS = {"piles": 9.0, "block": 9.0, "wall": 7.0, "steel": 6.5}
# Its platforms: those by the old trusses, wider ones on two stretches of girders, and one at the end of a truss.
LB_WIDE_NOW = LB_WIDE + [LB_ROAD_GIRDER + (8.6,), (835.9, LB_PIERS[10], 8.6), (LB_STANDING[1][2], LB_STANDING[1][2] + 11.0, 7.0)]


def lb_nodes():
    """The trusses' panel points (chainage, top chord above the rails), from abutment to abutment."""
    out = [(LB_WEST + LB_HUNG * k / 6, LB_HUNG_TOP) for k in range(6)]
    for i, t in enumerate(LB_PIERS[1:-1]):
        if i % 2 == 0:                            # from the arm in the west over the pier, and the 75 m span up to the next one
            out += [(t - d, h) for d, h in reversed(LB_ARM_TOP)] + [(t, LB_TOP)] + [(t + d, h) for d, h in LB_ANCHOR_TOP]
        else:                                     # the pier, the arm east of it and the truss hung from that arm
            out += [(t, LB_TOP)] + [(t + d, h) for d, h in LB_ARM_TOP]
            out += [(t + LB_ARM + LB_HUNG * k / 6, LB_HUNG_TOP) for k in range(1, 7 if i == len(LB_PIERS) - 3 else 6)]
    return out


def lb_girders(t):
    """Whether chainage t is on the low girders of 1973."""
    return any(run[0] <= t <= run[-1] for run in LB_GIRDERS)


def lb_support_top(t, half):
    """The level a support carries: the trusses' floor, or the girders where they lie or end on it."""
    return LB_GIRDER if lb_girders(t - half) or lb_girders(t + half) else LB_FLOOR


def lb_truss_floor(m, from_t, to_t):
    """The floor of a stretch in the trusses, with its ballast, roads and footways; the north side begins at chainage 0."""
    z = lambda t: t - LB_TM
    for ta, tb, sides in ((from_t, min(to_t, LB_SOUTH0), (1,)), (max(from_t, LB_SOUTH0), to_t, (1, -1))):
        if ta >= tb:
            continue
        m.box("bridge_grey", -1.6 if len(sides) == 1 else -LB_EDGE, LB_EDGE, LB_FLOOR, LB_FLOOR + 0.6, z(ta), z(tb))
        m.box("gravel", -1.6, 1.6, LB_FLOOR + 0.6, LB_RAIL - 0.2, z(ta), z(tb))          # the track's ballast
        for s in sides:                                                                  # (+x is south)
            a, b = sorted((s * LB_ROAD[0], s * LB_ROAD[1]))
            m.box("concrete", a, b, LB_FLOOR + 0.6, LB_RAIL, z(ta), z(tb))
            a, b = sorted((s * LB_ROAD[1], s * LB_EDGE))
            m.box("paving", a, b, LB_FLOOR + 0.6, LB_RAIL + 0.15, z(ta), z(tb))


def lb_road_girders(m, ta, tb):
    """The latticed girders under both roads from ta to tb, and the brackets across them."""
    z = lambda t: t - LB_TM
    top, low, n = LB_RAIL - 0.75, LB_GIRDER + 0.15, max(1, round((tb - ta - 0.6) / 3.0))
    at = [ta + 0.3 + (tb - ta - 0.6) * k / n for k in range(n + 1)]
    for s in (-1, 1):
        for x in (s * 2.8, s * 4.9):
            for y in (top, low):
                m.box("steel", x - 0.15, x + 0.15, y - 0.15, y + 0.15, z(at[0]), z(at[-1]))
        x = s * 4.9
        for k, t in enumerate(at):
            m.box("steel", x - 0.08, x + 0.08, low, top, z(t) - 0.08, z(t) + 0.08)
            if k < n:
                m.beam("steel", (x, top if k % 2 else low, z(t)), (x, low if k % 2 else top, z(at[k + 1])), 0.16)
            if k % 2 == 0:
                a, b = sorted((s * LB_ROAD[0], s * (LB_EDGE - 0.1)))
                m.box("steel", a, b, LB_RAIL - 0.6, LB_RAIL - 0.35, z(t) - 0.12, z(t) + 0.12)


def lb_girder_span(m, ta, tb):
    """One of the 17 spans on girders: the railway on a pair of its own, open between its sleepers and beside it, the roads on theirs."""
    z = lambda t: t - LB_TM
    for x in (-0.8, 0.8):
        m.box("steel", x - 0.17, x + 0.17, LB_GIRDER + 0.5, LB_RAIL - 0.2, z(ta + 0.3), z(tb - 0.3))
    lb_road_girders(m, ta, tb)
    for s in (-1, 1):
        a, b = sorted((s * LB_ROAD[0], s * LB_ROAD[1]))
        m.box("concrete", a, b, LB_RAIL - 0.35, LB_RAIL, z(ta), z(tb))
        a, b = sorted((s * LB_ROAD[1], s * LB_EDGE))
        m.box("paving", a, b, LB_RAIL - 0.35, LB_RAIL + 0.15, z(ta), z(tb))
        x = s * (LB_ROAD[0] - 0.05)                        # the railing between the road and the railway
        for y in (0.55, 1.05):
            m.box("iron", x - 0.04, x + 0.04, LB_RAIL + y, LB_RAIL + y + 0.08, z(ta), z(tb))
        for k in range(int((tb - ta) // 6.0)):
            t = ta + 3.0 + 6.0 * k
            m.box("iron", x - 0.05, x + 0.05, LB_RAIL - 0.35, LB_RAIL + 1.1, z(t) - 0.05, z(t) + 0.05)


def lb_trusses(m, steel, stretches):
    """The trusses: two planes either side of the track, each coming to a point on one post over a pier, with cross ties at the top.
    From every upper panel point two diagonals go down to the middle of the panels beside it, and a hanger to the floor. A stretch gives the
    chainages of its first and last panel point, and the feet of the sloping posts that end it (None: the bridge's own end, upright)."""
    z = lambda t: t - LB_TM
    nodes, low = lb_nodes(), LB_FLOOR + 0.3
    for first, last, foot_a, foot_b in stretches:
        keep = [i for i, (t, _) in enumerate(nodes) if (first is None or t > first - 0.1) and (last is None or t < last + 0.1)]
        for s in (-1, 1):
            x = s * LB_TRUSS_X
            for i in keep[:-1]:
                (t0, h0), (t1, h1) = nodes[i], nodes[i + 1]
                y0, y1 = LB_RAIL + h0, LB_RAIL + h1
                m.beam(steel, (x, low, z(t0)), (x, low, z(t1)), 0.6)
                m.beam(steel, (x, y0, z(t0)), (x, y1, z(t1)), 0.6)
                for t, h, y in ((t0, h0, y0), (t1, h1, y1)):
                    m.beam(steel, (x, y, z(t)), (x, low, z((t0 + t1) / 2)), 0.3 if h == LB_HUNG_TOP else 0.55 if h == LB_TOP else 0.45)
            for i in keep:
                t, h = nodes[i]                                    # a post over a pier and at a joint, a thin hanger elsewhere
                post = i in (0, len(nodes) - 1) or any(abs(abs(t - p) - LB_ARM) < 0.1 for p in LB_PIERS)
                m.beam(steel, (x, low, z(t)), (x, LB_RAIL + h, z(t)), 0.8 if h == LB_TOP else 0.5 if post else 0.2)
            for foot, i in ((foot_a, keep[0]), (foot_b, keep[-1])):
                if foot is not None:
                    t, h = nodes[i]
                    m.beam(steel, (x, low, z(foot)), (x, LB_RAIL + h, z(t)), 0.6)
                    m.beam(steel, (x, low, z(min(foot, t))), (x, low, z(max(foot, t))), 0.6)
        for i in keep:
            t, h = nodes[i]
            for y in (h, 7.0) if h == LB_TOP else (h,):            # and one lower down between the posts over a pier
                m.beam(steel, (-LB_TRUSS_X, LB_RAIL + y, z(t)), (LB_TRUSS_X, LB_RAIL + y, z(t)), 0.35)


def lb_stone(m, mat, t, low, high, y0, y1):
    """A piece of a stone pier with rounded ends between y0 and y1, from its half size (across, along) below to that above."""
    ring = []
    for y, (across, along) in ((y0, low), (y1, high)):
        for s in (1, -1):
            for k in range(5):
                a = math.radians(45.0 * (k - 2))
                ring.append((s * (across - along + along * math.cos(a)), y, t - LB_TM + s * along * math.sin(a)))
    m.solid(mat, ring, [tuple(range(10)), tuple(range(10, 20))] + [(k, (k + 1) % 10, (k + 1) % 10 + 10, k + 10) for k in range(10)])


def lb_stone_pier(m, t, bearings):
    """A pier of 1902: the base down into the river, its rim with a slope up to the shaft, and the bearings under the trusses."""
    rim = LB_RIM_HIGH if t in LB_HIGH else LB_RIM_Y
    lb_stone(m, "stone_cream", t, LB_BASE, LB_BASE, -6.0, rim - 0.4)
    lb_stone(m, "stone_cream", t, LB_RIM, LB_RIM, rim - 0.4, rim)
    lb_stone(m, "stone_cream", t, LB_RIM, LB_SHAFT_FOOT, rim, rim + 0.7)
    lb_stone(m, "stone_cream", t, LB_SHAFT_FOOT, LB_SHAFT_TOP, rim + 0.7, LB_GIRDER - 0.4)
    lb_stone(m, "concrete_dark", t, LB_SHAFT_FOOT, LB_SHAFT_FOOT, LB_GIRDER - 0.4, LB_GIRDER)
    if bearings:
        for x in (-LB_TRUSS_X, LB_TRUSS_X):
            m.box("iron", x - 0.5, x + 0.5, LB_GIRDER, LB_FLOOR, t - LB_TM - 0.5, t - LB_TM + 0.5)


def lb_new_support(m, t, half, kind):
    """A support put up since 1967 (LB_NEW)."""
    z, top, across = t - LB_TM, lb_support_top(t, half), LB_ACROSS[kind]
    if kind == "steel":
        reach = across - 0.3
        for zz in (z - half + 0.3, z + half - 0.3):
            for k in range(5):
                x, x1 = reach * (k - 2) / 2, reach * (k - 1) / 2
                m.box("steel", x - 0.15, x + 0.15, -1.0, top - 0.6, zz - 0.15, zz + 0.15)
                if k < 4:
                    for y0, y1 in ((0.6, 5.8), (5.8, top - 0.8)):
                        m.beam("steel", (x, y0 if k % 2 else y1, zz), (x1, y1 if k % 2 else y0, zz), 0.14)
            for y in (0.6, 5.8):
                m.box("steel", -reach, reach, y - 0.1, y + 0.1, zz - 0.1, zz + 0.1)
            m.box("steel", -across, across, top - 0.6, top, zz - 0.3, zz + 0.3)
        for x in (-reach, reach):
            for y0, y1 in ((0.6, 5.8), (5.8, top - 0.8)):
                m.beam("steel", (x, y0, z - half + 0.3), (x, y1, z + half - 0.3), 0.14)
    elif kind == "piles":
        m.box("concrete", -6.5, 6.5, 6.0, top, z - 2.2, z + 2.2)
        m.box("concrete_dark", -across, across, 4.6, 6.0, z - half, z + half)
        for k in range(7):
            x = (across - 0.5) * (k - 3) / 3
            for zz in (z - half + 0.5, z, z + half - 0.5):
                m.box("concrete", x - 0.22, x + 0.22, -6.0, 4.6, zz - 0.22, zz + 0.22)
    elif kind == "block":
        m.box("concrete", -6.5, 6.5, 2.0, top, z - min(half, 2.4), z + min(half, 2.4))
        m.box("concrete_dark", -across, across, -6.0, 2.0, z - half, z + half)
    else:
        m.box("concrete", -across, across, -2.0, top, z - half, z + half)
    for run in LB_GIRDERS:                                 # the bearing of the truss that ends where the girders begin
        for end, a, b in ((run[0], -1.5, 0.0), (run[-1], 0.0, 1.5)):
            if abs(end - t) <= half:
                m.box("concrete_dark", -3.0, 3.0, top, LB_FLOOR, end - LB_TM + a, end - LB_TM + b)


def lb_real(m, bridge):
    """The bridge as built (LB_1902_ID), or as it stands since 1973 (LB_ID)."""
    z = lambda t: t - LB_TM
    now = bridge == LB_ID
    if now:
        for ta, tb in ((LB_T0, LB_GIRDERS[0][0]), (LB_GIRDERS[0][-1], LB_GIRDERS[1][0]), (LB_GIRDERS[1][-1], LB_T1)):
            lb_truss_floor(m, ta, tb)
        for run in LB_GIRDERS:
            for ta, tb in zip(run, run[1:]):
                lb_girder_span(m, ta, tb)
        lb_road_girders(m, LB_ROAD_GIRDER[0] + 2.4, LB_ROAD_GIRDER[1] - 2.4)
    else:
        lb_truss_floor(m, LB_T0, LB_T1)
    for r in (-0.5, 0.5):                                  # two rails a metre apart
        m.box("steel", r - 0.04, r + 0.04, LB_RAIL - 0.2, LB_RAIL, z(LB_T0), z(LB_T1))
    sleepers_z(m, 0.0, LB_RAIL - 0.18, z(LB_T0), z(LB_T1), length=2.0)    # metre-gauge sleepers under the rails (#988)
    for s, ta in ((1, LB_T0), (-1, LB_SOUTH0)):            # (+x is south: the westbound road, over the whole length)
        a, b = sorted((s * (LB_EDGE - 0.08), s * LB_EDGE))
        m.box("iron", a, b, LB_RAIL + 0.15, LB_RAIL + 1.2, z(ta), z(LB_T1))
        # lamps every 50 m on the outer railing (OSM: lit)
        t = ta + 25.0
        while t < LB_T1 - 10.0:
            x = s * (LB_EDGE - 0.2)
            m.box("iron", x - 0.08, x + 0.08, LB_RAIL + 0.15, LB_RAIL + 6.0, z(t) - 0.08, z(t) + 0.08)
            m.box("light_warm", x - 0.3, x + 0.3, LB_RAIL + 6.0, LB_RAIL + 6.4, z(t) - 0.3, z(t) + 0.3)
            lamp_light(bridge, x, LB_RAIL + 6.2, z(t))
            t += 50.0
    # the widenings of the outline: platforms beside the deck, on both sides
    for ta, tb, w in LB_WIDE_NOW if now else LB_WIDE:
        for s in (-1, 1):
            a, b = sorted((s * LB_EDGE, s * w))
            m.box("paving", a, b, LB_FLOOR + 0.6, LB_RAIL + 0.15, z(ta), z(tb))
            a, b = sorted((s * (w - 0.08), s * w))
            m.box("iron", a, b, LB_RAIL + 0.15, LB_RAIL + 1.2, z(ta), z(tb))
    # west of the trusses the track runs between two low girders over the riverside street
    for s in (-1, 1):
        a, b = sorted((s * 1.8, s * 2.3))
        m.box("bridge_grey", a, b, LB_FLOOR + 0.6, LB_RAIL + 1.0, z(LB_T0), z(LB_WEST))
    lb_trusses(m, "bridge_rust" if now else "bridge_grey", LB_STANDING if now else [(None, None, None, None)])
    # the piers of 1902; the abutments, and the wall at the end of the street span
    for t in LB_PIERS[1:-1]:
        lb_stone_pier(m, t, bearings=not (now and lb_girders(t)))
    if now:
        for t, half, kind in LB_NEW:
            lb_new_support(m, t, half, kind)
    m.box("stone_cream", -LB_EDGE, LB_EDGE, -2.0, LB_FLOOR, z(LB_WEST) - 3.0, z(LB_WEST) + 3.0)
    m.box("stone_cream", -LB_EDGE, LB_EDGE, -2.0, LB_FLOOR, z(LB_EAST), z(LB_T1))
    m.box("concrete_dark", -1.6, LB_EDGE, -2.0, LB_FLOOR, z(LB_T0), z(LB_T0) + 6.0)


def lb_build(m, bridge):
    lb_real(m, bridge)
    finish(m, bridge)


LB_MID = along(LB_A, LB_B, LB_TM)
LB_LAT, LB_LON = origin_at(lambda m: lb_build(m, LB_ID), LB_ID, LB_MID[0], LB_MID[1], LB_HEADING)
LB_1902_LAT, LB_1902_LON = origin_at(lambda m: lb_build(m, LB_1902_ID), LB_1902_ID, LB_MID[0], LB_MID[1], LB_HEADING)


@landmark(
    LB_ID, "Long Biên Bridge",
    "Hanoi's steel bridge over the Red River, about 1.7 km long, opened in 1902 and seen as it stands since the war. Bombs brought down "
    "many of its spans in 1967 and 1972; since March 1973 low, plain girders on extra piers fill the gaps between the cantilever trusses "
    "that still stand. A metre-gauge railway runs through the middle, with a one-lane road each side of it, for motorcycles, bicycles and "
    "pedestrians, where traffic keeps to the left, and a footway on the outside of each road.",
    "Long Biên Bridge",
    dict(latitude=LB_LAT, longitude=LB_LON, heading_deg=LB_HEADING, osm="way/874082896"),
    structure=dict(rail_speed_kmh=80),
    jobs=0, basement_levels=0, depth_m=10.0)
def long_bien(m):
    lb_build(m, LB_ID)


@landmark(
    LB_1902_ID, "Long Biên Bridge (1902)",
    "Hanoi's steel cantilever truss bridge over the Red River, opened in 1902, about 1.7 km long, as it was built: 19 spans, "
    "long and short by turns, their trusses highest over the piers. A metre-gauge railway runs "
    "through the middle of its trusses, with a one-lane road each side of it, for motorcycles, bicycles and pedestrians, where "
    "traffic keeps to the left, and a footway on the outside of each road.",
    "Long Biên Bridge",
    dict(latitude=LB_1902_LAT, longitude=LB_1902_LON, heading_deg=LB_HEADING, osm="way/874082896"),
    structure=dict(rail_speed_kmh=80),
    jobs=0, basement_levels=0, depth_m=10.0)
def long_bien_1902(m):
    lb_build(m, LB_1902_ID)


# Turning the bridge of 1902 into today's: 17 girder spans on 13 new piers, and six supports under the trusses (an estimate).
PACK.setdefault("stages", {})[LB_ID] = {"upgrade": 35, "earlier": [{"id": LB_1902_ID, "pieces": [LB_1902_ID], "since": "1902", "price": 130}]}


def lb_tables(bridge):
    g = lambda x, y, t: game_point(bridge, x, y, t - LB_TM)
    now, solids = bridge == LB_ID, []
    for t, half_across, half_along in ([(LB_WEST, LB_EDGE, 3.0)] + [(t, *LB_RIM) for t in LB_PIERS[1:-1]]
                                       + [((LB_EAST + LB_T1) / 2, LB_EDGE, (LB_T1 - LB_EAST) / 2)]):
        gx, _, gz = g(0.0, 0.0, t)
        solids.append((gx, gz, half_across, half_along, LB_FLOOR))
    under, low = [(LB_T0, LB_FLOOR), (LB_TM, LB_FLOOR), (LB_T1, LB_FLOOR)], LB_FLOOR
    if now:
        for t, half, kind in LB_NEW:
            gx, _, gz = g(0.0, 0.0, t)
            solids.append((gx, gz, LB_ACROSS[kind], half, LB_FLOOR))
        under, low = [(LB_T0, LB_FLOOR)], LB_GIRDER          # lower along the girders
        for ta, tb in [LB_ROAD_GIRDER] + [(run[0], run[-1]) for run in LB_GIRDERS]:
            under += [(ta - 0.1, LB_FLOOR), (ta, LB_GIRDER), (tb, LB_GIRDER), (tb + 0.1, LB_FLOOR)]
        under.append((LB_T1, LB_FLOOR))
    deck = []
    for t, y in under:
        gx, _, gz = g(0.0, 0.0, t)
        deck.append((gx, gz, y))

    def line(x, y, ta, tb):
        return rows([g(x, y, ta), g(x, y, (ta + tb) / 2), g(x, y, tb)])

    return "\n".join([
        "[clearance]",
        f"solids = {rows(solids)}",
        f"deck = {rows(deck)}",
        f"deck_half_width_m = {num(LB_EDGE)}",
        "deck_x = 0.0",
        f"deck_depth_m = {num(LB_RAIL + LB_TOP + 0.5 - low)}",
        "",
        # The railway: OSM ways 702874832 and 28366870, railway=rail, gauge 1000, electrified=no, one track, end to end.
        "[deck-rail]",
        'network = "rail"',
        'rail = "heavy"',
        "tracks = 1",
        'electrification = "none"',
        "gauge_mm = 1000",
        f"line = {line(0.0, LB_RAIL, LB_T0, LB_T1)}",
        "",
        # Westbound, south of the rails, the whole length (ways 163049860 and 1576542464): one lane, one way, east to west.
        "[deck-road-westbound]",
        'network = "road"',
        'preset = "core.rural-road"',     # one lane in the middle of its 2.5 m (#1601)
        "lanes = [1, 0]",
        "lane_width_m = 2.5",
        "speed_kmh = 50",
        'lane_users = ["driving motorcycle+bike"]',
        f"line = {line(LB_ROAD_X, LB_RAIL, LB_T1, LB_T0)}",
        "",
        # Eastbound, north of the rails, from chainage 0 (way 452316545): one lane, one way, west to east.
        "[deck-road-eastbound]",
        'network = "road"',
        'preset = "core.rural-road"',     # one lane in the middle of its 2.5 m (#1601)
        "lanes = [1, 0]",
        "lane_width_m = 2.5",
        "speed_kmh = 50",
        'lane_users = ["driving motorcycle+bike"]',
        f"line = {line(-LB_ROAD_X, LB_RAIL, LB_SOUTH0, LB_T1)}",
        "",
        # The footways outside the roads: south (way 1529278940) the whole length, north (way 1525696394) from chainage 0.
        "[deck-path-south]",
        'network = "path"',
        'preset = "core.footpath"',
        f"line = {line(LB_PATH_X, LB_RAIL + 0.15, LB_T0, LB_T1)}",
        "",
        "[deck-path-north]",
        'network = "path"',
        'preset = "core.footpath"',
        f"line = {line(-LB_PATH_X, LB_RAIL + 0.15, LB_SOUTH0, LB_T1)}",
        "",
    ])


for bridge in (LB_ID, LB_1902_ID):
    EXTRA[bridge] = lb_tables(bridge)


# =============================================================================
# Monas (Monumen Nasional), Jakarta (rights: model stylised from published overall dimensions only)
# =============================================================================

MONAS_ID = "monas"
MO_LAT, MO_LON = -6.1754049, 106.8271669     # the centre of its parts (OSM)
MO_H = 137.0                                 # Wikidata (OSM: 132)


def monas_real(m):
    # the base platform (63.5 m, 6 m high) and the four stairs out to the outline's 91.8 m
    m.box("marble_white", -31.75, 31.75, 0.0, 6.0, -31.75, 31.75)
    for k in range(4):
        a = math.radians(90.0 * k)
        ux, uz = math.sin(a), math.cos(a)
        wx, wz = uz * 35.0, -ux * 35.0
        p = [(ux * 31.75 - wx, 0.0, uz * 31.75 - wz), (ux * 31.75 + wx, 0.0, uz * 31.75 + wz),
             (ux * 45.9 - wx, 0.0, uz * 45.9 - wz), (ux * 45.9 + wx, 0.0, uz * 45.9 + wz),
             (ux * 31.75 - wx, 6.0, uz * 31.75 - wz), (ux * 31.75 + wx, 6.0, uz * 31.75 + wz)]
        m.solid("marble_white", p, [(0, 1, 3, 2), (0, 1, 5, 4), (2, 3, 5, 4), (0, 2, 4), (1, 3, 5)])
    # the cup: square tiers flaring out from 24 m to 40.5 m between 6.6 and 21 m, then the 18.8 m neck to 23 m
    m.box("marble_white", -12.0, 12.0, 6.0, 14.0, -12.0, 12.0)
    sq_frustum(m, "marble_white", 0.0, 0.0, 12.0, 14.8, 14.0, 16.0)
    sq_frustum(m, "marble_white", 0.0, 0.0, 14.8, 17.9, 16.0, 17.0)
    sq_frustum(m, "marble_white", 0.0, 0.0, 17.9, 20.25, 17.0, 21.0)
    m.box("marble_white", -9.4, 9.4, 21.0, 23.0, -9.4, 9.4)
    # the obelisk: 13.1 m at 23 m, tapering to 108 m
    sq_frustum(m, "marble_white", 0.0, 0.0, 6.55, 4.0, 23.0, 108.0)
    # the viewing platform, 108 to 115 m
    sq_frustum(m, "marble_white", 0.0, 0.0, 4.0, 6.55, 108.0, 113.5)
    m.box("glass", -6.3, 6.3, 110.0, 113.0, -6.3, 6.3)
    sq_frustum(m, "marble_white", 0.0, 0.0, 6.55, 4.75, 113.5, 115.0)
    # the flame: gold, a cone and four tongues to the 137 m
    m.frustum("gold", 0.0, 0.0, 3.9, 2.4, 115.0, 121.0, seg=12)
    m.frustum("gold", 0.0, 0.0, 2.4, 0.0, 121.0, MO_H, seg=12)
    for k in range(4):
        a = math.radians(45.0 + 90.0 * k)
        x, zz = 1.8 * math.sin(a), 1.8 * math.cos(a)
        m.frustum("gold", x, zz, 1.4, 0.0, 119.0, 129.0, seg=6)
    beacon(MONAS_ID, m, 0.0, 113.0, 6.6)
    beacon(MONAS_ID, m, 0.0, 113.0, -6.6)


def monas_build(m):
    monas_real(m)
    finish(m, MONAS_ID)


MO_LAT2, MO_LON2 = origin_at(monas_build, MONAS_ID, MO_LAT, MO_LON, 0.0)


@landmark(
    MONAS_ID, "National Monument (Monas)",
    "Jakarta's National Monument, finished in 1975, 137 m high: a marble obelisk rising from a square cup on a raised platform "
    "with stairs on its four sides, a viewing platform near the top and a gilded flame crowning it." + REPLICA,
    "National Monument",
    dict(latitude=MO_LAT2, longitude=MO_LON2, heading_deg=0.0, osm="way/1159084257"),
    storeys=2, jobs=80, basement_levels=1, depth_m=8.0)
def monas(m):
    monas_build(m)


# OSM opening_hours Tu-Su 08:00-16:00; ticket (in euros) and capacity are estimates.
attraction(MONAS_ID, "landmark", 5000, 8, 16, "tue-sun", 1, 90, True)


# =============================================================================
# Shapes for the temples, the covered bridge and the statue
# =============================================================================

def obox(m, mat, cx, cz, hw, hd, deg, y0, y1):
    """A box with half sizes hw (across) and hd (along), turned deg degrees clockwise seen from above (+Z towards +X) about Y."""
    sq_frustum_rect(m, mat, cx, cz, hw, hd, hw, hd, deg, y0, y1)


def placer(cx, cz, deg):
    """(u across, y, v along) in a frame turned deg degrees clockwise about (cx, cz) to the model's (x, y, z)."""
    a = math.radians(deg)
    s, c = math.sin(a), math.cos(a)
    return lambda u, y, v: (cx + u * c + v * s, y, cz - u * s + v * c)


def sq_frustum_rect(m, mat, cx, cz, hw0, hd0, hw1, hd1, deg, y0, y1):
    """A rectangular frustum: half sizes hw0, hd0 at y0 and hw1, hd1 at y1, turned deg degrees."""
    P = placer(cx, cz, deg)
    p = [P(u * hw0, y0, v * hd0) for u, v in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    p += [P(u * hw1, y1, v * hd1) for u, v in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def ogable(m, mat, cx, cz, hw, hd, deg, y, rise, hip=0.0):
    """A pitched roof over a turned rectangle (half sizes hw across, hd along), its ridge along hd; hip > 0 slopes its ends."""
    P = placer(cx, cz, deg)
    p = [P(-hw, y, -hd), P(hw, y, -hd), P(hw, y, hd), P(-hw, y, hd), P(0.0, y + rise, -hd + hip), P(0.0, y + rise, hd - hip)]
    m.solid(mat, p, [(0, 1, 2, 3), (0, 3, 5, 4), (1, 2, 5, 4), (0, 1, 4), (3, 2, 5)])


def lathe(m, mat, cx, cz, profile, seg=16):
    """A round shape from a [(y, r), ...] profile, bottom to top: a stack of frustums."""
    for (y0, r0), (y1, r1) in zip(profile, profile[1:]):
        m.frustum(mat, cx, cz, r0, r1, y0, y1, seg=seg)


def prang_at(m, cx, cz, half, h, y0, mat="porcelain"):
    """A prang (see prang()) standing at the level y0."""
    sub = Mesh()
    prang(sub, cx, cz, half, h, mat)
    for key, (pos, nor, idx) in sub.parts.items():
        dpos, dnor, didx = m._part(key)
        base = len(dpos)
        dpos.extend((x, round(y + y0, 4), z) for x, y, z in pos)
        dnor.extend(nor)
        didx.extend(i + base for i in idx)


def pane(m, mat, P, u0, u1, y0, y1, v):
    """One flat rectangle facing out of a wall (P: a placer, v its distance out): windows, doors and bands."""
    m.face(mat, [P(u0, y0, v), P(u1, y0, v), P(u1, y1, v), P(u0, y1, v)], P((u0 + u1) / 2, (y0 + y1) / 2, v - 1.0))


def arch_pane(m, mat, P, u, y0, y1, hw, v, pointed=False):
    """One flat arched opening facing out of a wall, hw half its width, y1 the top of its arch."""
    rise = min(hw * (1.5 if pointed else 1.0), (y1 - y0) * 0.6)
    pts = [P(u - hw, y0, v), P(u + hw, y0, v), P(u + hw, y1 - rise, v)]
    if pointed:
        pts += [P(u + hw * 0.72, y1 - rise * 0.42, v), P(u, y1, v), P(u - hw * 0.72, y1 - rise * 0.42, v)]
    else:
        pts += [P(u + hw * 0.71, y1 - rise * 0.29, v), P(u, y1, v), P(u - hw * 0.71, y1 - rise * 0.29, v)]
    pts.append(P(u - hw, y1 - rise, v))
    m.face(mat, pts, P(u, (y0 + y1) / 2, v - 1.0))


def pbox(m, mat, P, u0, u1, y0, y1, v0, v1):
    """A box in a placer's frame: across u0..u1, out v0..v1."""
    p = [P(u, y, v) for y in (y0, y1) for u, v in ((u0, v0), (u1, v0), (u1, v1), (u0, v1))]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def pgable(m, mat, P, u0, u1, y0, y1, v0, v1):
    """A triangular gable in a placer's frame: its base u0..u1 at y0, its point at y1, v0..v1 thick."""
    um = (u0 + u1) / 2
    p = [P(u0, y0, v0), P(u1, y0, v0), P(um, y1, v0), P(u0, y0, v1), P(u1, y0, v1), P(um, y1, v1)]
    m.solid(mat, p, [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])


def flight(m, mat, P, hw, y0, y1, v0, v1, n):
    """A flight of n steps in a placer's frame: 2 hw wide, from y0 at v1 (outside) up to y1 at v0."""
    for k in range(n):
        a = v1 + (v0 - v1) * k / n
        pbox(m, mat, P, -hw, hw, y0, y0 + (y1 - y0) * (k + 1) / n, v0, a)


def gallery(m, pts, width, wall, ridge, outward):
    """A roofed gallery along a closed polygon of (x, z) points, width metres to one side of it (outward or inward)."""
    n = len(pts)
    area = sum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n)) / 2
    side = (1.0 if area > 0 else -1.0) * (1.0 if outward else -1.0)
    for i in range(n):
        (ax, az), (bx, bz), (cx, cz) = pts[i], pts[(i + 1) % n], pts[(i + 2) % n]
        length = math.hypot(bx - ax, bz - az)
        if length < 0.5:
            continue
        dx, dz = (bx - ax) / length, (bz - az) / length
        nx, nz = side * dz, -side * dx                       # to the gallery's side of the line
        # at a corner that turns away from the gallery's side, run on by its width to close the corner
        ex, ez = cx - bx, cz - bz
        turn = (dx * ez - dz * ex) * (1.0 if area > 0 else -1.0)
        run = width if (turn > 0) == outward else 0.0
        bx2, bz2 = bx + dx * run, bz + dz * run
        a_in, b_in = (ax, az), (bx2, bz2)
        a_out, b_out = (ax + nx * width, az + nz * width), (bx2 + nx * width, bz2 + nz * width)
        quad = [a_in, b_in, b_out, a_out]
        p = [(x, 0.0, z) for x, z in quad] + [(x, wall, z) for x, z in quad]
        m.solid("whitewash", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        ra = (ax + nx * width / 2, ridge, az + nz * width / 2)
        rb = (bx2 + nx * width / 2, ridge, bz2 + nz * width / 2)
        o = 0.4
        p = [(ax - nx * o, wall, az - nz * o), (bx2 - nx * o, wall, bz2 - nz * o),
             (bx2 + nx * (width + o), wall, bz2 + nz * (width + o)), (ax + nx * (width + o), wall, az + nz * (width + o)), ra, rb]
        m.solid("roof_orange", p, [(0, 1, 2, 3), (0, 1, 5, 4), (3, 2, 5, 4), (0, 3, 4), (1, 2, 5)])


# =============================================================================
# Japanese Covered Bridge (Chùa Cầu), Hội An
# =============================================================================

CC_ID = "japanese-covered-bridge"
CC_W, CC_E = (15.8771236, 108.3259381), (15.8771109, 108.3261079)   # the ends of the footway (OSM way 39268284)
CC_HEADING = round(bearing(CC_W, CC_E), 2)                         # west to east
CC_MID = ((CC_W[0] + CC_E[0]) / 2, (CC_W[1] + CC_E[1]) / 2)
CC_LEN = round(distance(CC_W, CC_E), 2)                            # 18.2 m (Wikidata: 18 m)
CC_HALF = CC_LEN / 2
# The building's outline (OSM way 631074476): the covered bridge and, on its north side, the temple.
CC_OUTLINE = [(15.8771610, 108.3259409), (15.8771574, 108.3259867), (15.8772229, 108.3259923), (15.8772166, 108.3260718),
              (15.8771508, 108.3260662), (15.8771472, 108.3261110), (15.8771109, 108.3261079), (15.8770881, 108.3261059),
              (15.8771017, 108.3259358), (15.8771236, 108.3259381)]
CC_FLOOR = 0.6                         # the walking level above the banks (estimate)
CC_EAVES, CC_RIDGE = 3.4, 5.8          # the bridge's roof (estimate)
CC_TEMPLE_RIDGE = 6.4                  # the temple's roof (estimate)
CC_PIERS = (-3.0, 3.0)                 # two piers in the stream (stylised)


def cc_outline_local():
    pts = [local(CC_MID, CC_HEADING, p) for p in CC_OUTLINE]
    xs = [x for x, _ in pts]
    north = min(xs)                                      # the temple's far side (north is the model's -x)
    bridge = [p for p in pts if abs(p[1]) > CC_HALF - 0.5]
    south = max(x for x, _ in bridge)
    north_eave = min(x for x, _ in bridge)
    temple = [p for p in pts if p[0] < north_eave - 1.0]
    return north_eave, south, north, min(z for _, z in temple), max(z for _, z in temple)


CC_N_EAVE, CC_S_EAVE, CC_T_N, CC_T_Z0, CC_T_Z1 = cc_outline_local()


def chua_cau_real(m):
    z0, z1 = -CC_HALF, CC_HALF
    xn, xs = CC_N_EAVE + 0.7, CC_S_EAVE - 0.7               # the floor and the walls inside the eaves
    # the stone abutments and the two piers in the stream, below the banks' level
    for z in (z0 + 1.0, z1 - 1.0):
        m.box("stone_cream", xn, xs, -2.5, CC_FLOOR - 0.4, z - 1.0, z + 1.0)
    for z in CC_PIERS:
        m.box("stone_cream", xn + 0.3, xs - 0.3, -2.5, CC_FLOOR - 0.4, z - 0.5, z + 0.5)
    m.box("timber_dark", xn, xs, CC_FLOOR - 0.4, CC_FLOOR, z0, z1)
    # posts, a low wall with benches each side, the roof on its eaves
    k = 0
    while True:
        z = z0 + 0.3 + k * (CC_LEN - 0.6) / 7
        if z > z1:
            break
        for x in (xn + 0.15, xs - 0.15):
            m.box("timber_dark", x - 0.13, x + 0.13, CC_FLOOR, CC_EAVES, z - 0.13, z + 0.13)
        k += 1
    for x in (xn, xs - 0.3):
        m.box("timber", x, x + 0.3, CC_FLOOR, CC_FLOOR + 0.5, z0, z1)
    m.gable_roof("terracotta", CC_N_EAVE, CC_S_EAVE, z0, z1, CC_EAVES, CC_RIDGE - CC_EAVES, along="z")
    # the temple on the north side, over the stream on its own piers, its hipped roof
    m.box("stone_cream", CC_T_N + 0.5, xn, -2.5, CC_FLOOR, CC_T_Z0 + 0.5, CC_T_Z1 - 0.5)
    m.box("timber", CC_T_N + 0.5, xn, CC_FLOOR, CC_EAVES + 0.2, CC_T_Z0 + 0.5, CC_T_Z1 - 0.5)
    m.gable_roof("terracotta", CC_T_N, CC_N_EAVE + 1.0, CC_T_Z0, CC_T_Z1, CC_EAVES + 0.2, CC_TEMPLE_RIDGE - CC_EAVES - 0.2,
                 along="x", hip=1.6)


def chua_cau_build(m):
    chua_cau_real(m)
    finish(m, CC_ID)


CC_LAT, CC_LON = origin_at(chua_cau_build, CC_ID, CC_MID[0], CC_MID[1], CC_HEADING)


@landmark(
    CC_ID, "Japanese Covered Bridge",
    "The covered footbridge over a stream in the old town of Hội An, known as the Japanese Bridge: 18 m long, its wooden floor "
    "under a tiled roof, with a small temple built onto its north side. People cross it on foot.",
    "Japanese Covered Bridge",
    dict(latitude=CC_LAT, longitude=CC_LON, heading_deg=CC_HEADING, osm="way/39268284"),
    jobs=0, basement_levels=0, depth_m=3.0)
def chua_cau(m):
    chua_cau_build(m)


def cc_tables():
    g = lambda x, y, z: game_point(CC_ID, x, y, z)
    xn, xs = CC_N_EAVE + 0.7, CC_S_EAVE - 0.7
    solids = []
    for z in CC_PIERS:
        gx, _, gz = g((xn + xs) / 2, 0.0, z)
        solids.append((gx, gz, (xs - xn) / 2 - 0.3, 0.5, CC_FLOOR - 0.4))
    deck = []
    for z in (-CC_HALF, CC_HALF):
        _, _, gz = g(0.0, 0.0, z)
        deck.append((gz, CC_FLOOR - 0.4))
    line = rows([g(0.0, CC_FLOOR, -CC_HALF), g(0.0, CC_FLOOR, 0.0), g(0.0, CC_FLOOR, CC_HALF)])
    return "\n".join([
        "[clearance]",
        f"solids = {rows(solids)}",
        f"deck = {rows(deck)}",
        f"deck_half_width_m = {num((xs - xn) / 2)}",
        f"deck_x = {num(g((xn + xs) / 2, 0.0, 0.0)[0])}",
        f"deck_depth_m = {num(CC_RIDGE - (CC_FLOOR - 0.4))}",
        "",
        # The footway (OSM way 39268284: highway=footway, covered, vehicle=no), from end to end.
        "[deck-path]",
        'network = "path"',
        'preset = "core.footpath"',
        f"line = {line}",
        "",
    ])


EXTRA[CC_ID] = cc_tables()
# A sight people walk across: free and always open (an estimate; OSM has no fee or hours).
attraction(CC_ID, "landmark", 300, 0, 24, "daily", 0, 15, True)


# =============================================================================
# Pha That Luang, Vientiane
# =============================================================================

TL_ID = "pha-that-luang"
TL_LAT, TL_LON = 17.9766611, 102.6364964     # the middle of the cloister's outer outline (OSM relation 273288)
TL_HEADING = 76.4                            # the cloister's and the stupa's axes; four-fold symmetric
TL_OUT = (50.2, 47.8)                        # the cloister's outer half sizes (x, z): 100.4 by 95.6 m (OSM)
TL_IN = (41.95, 39.95)                       # the courtyard's: 83.9 by 79.9 m (OSM)
TL_BASE = (28.9, 29.6)                       # the stupa's base: 57.8 by 59.2 m (OSM)
TL_WALL, TL_RIDGE = 4.5, 7.0                 # the cloister (estimate)
TL_H = 45.0                                  # the stupa's top (estimate: no height in Wikidata or OSM)


def that_luang_real(m):
    (ox, oz), (ix, iz) = TL_OUT, TL_IN
    m.box("paving", -ix, ix, 0.0, 0.1, -iz, iz)
    # the cloister: four ranges round the courtyard, with a gate in the middle of each
    for s in (-1, 1):
        a, b = sorted((s * iz, s * oz))
        m.box("whitewash", -ox, ox, 0.0, TL_WALL, a, b)
        m.gable_roof("roof_red", -ox - 0.4, ox + 0.4, a - 0.4, b + 0.4, TL_WALL, TL_RIDGE - TL_WALL, along="x")
        a, b = sorted((s * ix, s * ox))
        m.box("whitewash", a, b, 0.0, TL_WALL, -iz, iz)
        m.gable_roof("roof_red", a - 0.4, b + 0.4, -oz, oz, TL_WALL, TL_RIDGE - TL_WALL, along="z")
        m.box("whitewash", -5.0, 5.0, 0.0, 8.0, min(s * (iz - 1.0), s * (oz + 1.0)), max(s * (iz - 1.0), s * (oz + 1.0)))
        m.pyramid_roof("gold", -5.0, 5.0, min(s * (iz - 1.0), s * (oz + 1.0)), max(s * (iz - 1.0), s * (oz + 1.0)), 8.0, 4.0)
        m.box("whitewash", min(s * (ix - 1.0), s * (ox + 1.0)), max(s * (ix - 1.0), s * (ox + 1.0)), 0.0, 8.0, -5.0, 5.0)
        m.pyramid_roof("gold", min(s * (ix - 1.0), s * (ox + 1.0)), max(s * (ix - 1.0), s * (ox + 1.0)), -5.0, 5.0, 8.0, 4.0)
    # the stupa: the base, the second terrace with its ring of small spires, the lotus terrace, the bulb and the spire
    bx, bz = TL_BASE
    m.box("stone_cream", -bx, bx, 0.0, 3.0, -bz, bz)
    m.box("gold", -bx - 0.2, bx + 0.2, 3.0, 3.4, -bz - 0.2, bz + 0.2)
    sq_frustum(m, "stone_cream", 0.0, 0.0, 23.0, 22.5, 3.4, 7.0)
    for side in range(4):
        for k in range(7):
            t = -19.5 + k * 6.5
            x, z = [(t, -21.5), (21.5, t), (-t, 21.5), (-21.5, -t)][side]
            m.frustum("gold", x, z, 1.0, 0.0, 7.0, 12.0, seg=6)
    sq_frustum(m, "gold", 0.0, 0.0, 15.0, 17.0, 7.0, 11.0)
    sq_frustum(m, "gold", 0.0, 0.0, 11.0, 12.5, 11.0, 14.5)
    sq_frustum(m, "gold", 0.0, 0.0, 12.5, 9.0, 14.5, 19.0)
    sq_frustum(m, "gold", 0.0, 0.0, 9.0, 7.5, 19.0, 21.0)
    sq_frustum(m, "gold", 0.0, 0.0, 7.5, 4.0, 21.0, 30.0)
    sq_frustum(m, "gold", 0.0, 0.0, 4.0, 1.8, 30.0, 38.0)
    sq_frustum(m, "gold", 0.0, 0.0, 1.8, 0.6, 38.0, 43.0)
    m.frustum("gold", 0.0, 0.0, 0.6, 0.0, 43.0, TL_H, seg=6)


def that_luang_build(m):
    that_luang_real(m)
    finish(m, TL_ID)


TL_LAT2, TL_LON2 = origin_at(that_luang_build, TL_ID, TL_LAT, TL_LON, TL_HEADING)


@landmark(
    TL_ID, "Pha That Luang",
    "The great gilded stupa of Vientiane, from 1566: a tall tapering spire over a "
    "bulb and a lotus terrace, on two square terraces ringed with small spires, inside a cloister about 100 m square with a "
    "gate in each side.",
    "Pha That Luang",
    dict(latitude=TL_LAT2, longitude=TL_LON2, heading_deg=TL_HEADING, osm="relation/273288"),
    storeys=1, jobs=40, basement_levels=0, depth_m=4.0)
def that_luang(m):
    that_luang_build(m)


# OSM opening_hours Mo-Su 8:00-17:00 and charge 10 000 LAK; the ticket in euros and the capacity are estimates.
attraction(TL_ID, "landmark", 3000, 8, 17, "daily", 1, 60, True)


# =============================================================================
# Wat Phra Kaew, Bangkok
# =============================================================================

PK_ID = "wat-phra-kaew"
PK_LAT, PK_LON = 13.7515249, 100.4926709     # the middle of the temple's grounds (OSM way 230010054)
PK_HEADING = 84.3                            # the grounds' axis, the ordination hall's front to the east
# The courtyard inside the gallery (OSM relation 10124: its inner ways 23756301 and 782453394).
PK_COURT = [
    (13.7519151, 100.4920717), (13.7517803, 100.4920784), (13.7517501, 100.4920799), (13.7517493, 100.4920115),
    (13.7514518, 100.4920379), (13.7514521, 100.4921123), (13.7514107, 100.4921131), (13.7511458, 100.4921354),
    (13.7510143, 100.4921477), (13.7510168, 100.4921895), (13.7508696, 100.4921997), (13.7508730, 100.4922512),
    (13.7509549, 100.4931175), (13.7511966, 100.4930804), (13.7515276, 100.4930298), (13.7515559, 100.4932015),
    (13.7516851, 100.4931811), (13.7518204, 100.4931577), (13.7517955, 100.4929778), (13.7521387, 100.4929338),
    (13.7521132, 100.4924713), (13.7520908, 100.4920630)]
PK_GALLERY = 6.0                             # the gallery's width outside the courtyard (about 6 m in OSM's rings)
# The buildings (OSM ways): centre, width across and length along their axis, the axis's bearing.
PK_UBOSOT = ((13.7511775, 100.4926060), 27.6, 60.3, 87.0)       # 23482983, the ordination hall of the Emerald Buddha
PK_CHEDI = (13.7516185, 100.4922870)                            # 23482988, Phra Si Rattana Chedi, 15.8 m across
PK_MONDOP = ((13.7516168, 100.4924831), 14.3, 13.5, 87.2)       # 23482989, the Phra Mondop (library)
PK_PRASAT = ((13.7516426, 100.4927279), 31.7, 32.2, 87.4)       # 23482990, Prasat Phra Thep Bidon (the royal pantheon)
PK_GOLDEN = [(13.7515175, 100.4929337), (13.7518134, 100.4929051)]   # 229771456 and 229771457, the two golden chedis, 9 m
PK_PRANGS = [(13.7521041, 100.4930582), (13.7519278, 100.4930843), (13.7517653, 100.4930921), (13.7515919, 100.4931216),
             (13.7514386, 100.4931577), (13.7512766, 100.4931825), (13.7511499, 100.4932129), (13.7509832, 100.4932391)]
PK_HALLS = [((13.7520143, 100.4922114), 11.3, 24.8, 86.1, 13.0),   # 23482985, Ho Phra Nak
            ((13.7520189, 100.4927758), 17.5, 33.0, 84.5, 16.0),   # 23482986, Ho Monthian Tham
            ((13.7519707, 100.4924905), 20.0, 12.5, 85.8, 12.0)]   # 23482987, Wihan Yot
PK_TERRACE = (-12.7, -9.0, 21.8, 43.4, 3.0, 1.8)   # the raised terrace Than Phaithi: middle, half sizes, turn, height (estimates)
PK_BELFRY = (62.2, -11.6)                    # OSM way 229771450, in the grounds' frame
PK_KHANTHARARAT = (59.3, 35.2)               # OSM way 229771451
PK_H = 42.0                                  # the pantheon's prang (estimate)


def pk_at(p):
    return local((PK_LAT, PK_LON), PK_HEADING, p)


# ---- Thai roofs: tiers of glazed tiles with a border, gilded gables and their finials ------------------------------------

def th_overlay(m, mat, quad, inset, lift, ref):
    """A strip of tiles on a slope: quad = its lower edge's ends, then the upper edge's (the last over the first), set in from the edges
    and lifted off the slope, away from ref."""
    a, b, c, d = quad
    mix = lambda p, q, t: tuple(p[i] + (q[i] - p[i]) * t for i in range(3))
    size = lambda p, q: math.sqrt(math.fsum((p[i] - q[i]) ** 2 for i in range(3)))
    lo, hi, up = size(a, b), size(d, c), size(mix(a, b, 0.5), mix(d, c, 0.5))
    if up < 2.4 * inset or min(lo, hi) < 2.4 * inset:
        return
    e = [b[i] - a[i] for i in range(3)]
    f = [d[i] - a[i] for i in range(3)]
    n = (e[1] * f[2] - e[2] * f[1], e[2] * f[0] - e[0] * f[2], e[0] * f[1] - e[1] * f[0])
    k = lift / math.sqrt(math.fsum(q * q for q in n))
    if math.fsum(n[i] * (a[i] - ref[i]) for i in range(3)) < 0:
        k = -k
    out = []
    for t, flip in ((inset / up, False), (1.0 - inset / up, True)):
        p, q = mix(a, d, t), mix(b, c, t)
        s = inset / size(p, q)
        ends = [mix(p, q, s), mix(p, q, 1.0 - s)]
        out += ends[::-1] if flip else ends
    m.face(mat, [tuple(p[i] + n[i] * k for i in range(3)) for p in out], ref)


def th_tiles(m, quad, colours, ref, edge=0.35, line=0.45):
    """The two inner colours of a slope: a line of tiles inside its border, and the field inside that."""
    th_overlay(m, colours[1], quad, edge, 0.05, ref)
    th_overlay(m, colours[2], quad, edge + line, 0.10, ref)


def th_skirt(m, P, hw0, hd0, y0, hw1, hd1, y1, colours, fascia=0.4):
    """The lowest tier, running round all four sides: from the eaves (hw0, hd0) at y0 up to (hw1, hd1) at y1."""
    lo = [(-hw0, -hd0), (hw0, -hd0), (hw0, hd0), (-hw0, hd0)]
    hi = [(-hw1, -hd1), (hw1, -hd1), (hw1, hd1), (-hw1, hd1)]
    p = [P(u, y0 - fascia, v) for u, v in lo] + [P(u, y0, v) for u, v in lo] + [P(u, y1, v) for u, v in hi]
    m.solid(colours[0], p, [(0, 1, 2, 3), (8, 9, 10, 11)] + [(i + k, (i + 1) % 4 + k, (i + 1) % 4 + 4 + k, i + 4 + k) for k in (0, 4) for i in range(4)])
    for i in range(4):
        j = (i + 1) % 4
        th_tiles(m, (P(lo[i][0], y0, lo[i][1]), P(lo[j][0], y0, lo[j][1]), P(hi[j][0], y1, hi[j][1]), P(hi[i][0], y1, hi[i][1])),
                 colours, P(0.0, y0 - 5.0, 0.0))


def th_horn(m, P, u, y, v, out, h, s=0.16):
    """A chofa: the slender curved finial at the point of a gable, leaning out."""
    a = [P(u - s, y - 0.3, v - s), P(u + s, y - 0.3, v - s), P(u + s, y - 0.3, v + s), P(u - s, y - 0.3, v + s)]
    b = [P(u - s * 0.7, y + h * 0.5, v + out * h * 0.38 - s * 0.7), P(u + s * 0.7, y + h * 0.5, v + out * h * 0.38 - s * 0.7),
         P(u + s * 0.7, y + h * 0.5, v + out * h * 0.38 + s * 0.7), P(u - s * 0.7, y + h * 0.5, v + out * h * 0.38 + s * 0.7)]
    m.solid("gold", a + b, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    m.solid("gold", b + [P(u, y + h, v + out * h * 0.30)], [(0, 1, 2, 3), (0, 1, 4), (1, 2, 4), (2, 3, 4), (3, 0, 4)])


def th_roof(m, P, sections, layers, colours, horn=2.0, gable="gold", inner="gold_dark"):
    """A roof in tiers. layers: the cross-section, (half width, height) at the eaves and at the top of each slope, from the lowest; the
    last ends in the ridge (half width 0). sections: (half length, lift) from the longest and lowest to the shortest and highest."""
    for n, (hd, lift) in enumerate(sections):
        drop = 0.35 + (lift - sections[n - 1][1] if n else 0.0)
        for uo, yo, ui, yi in layers:
            yo, yi = yo + lift, yi + lift
            half = [(-uo, yo - drop), (uo, yo - drop), (uo, yo)] + ([(ui, yi), (-ui, yi)] if ui > 0 else [(0.0, yi)]) + [(-uo, yo)]
            k = len(half)
            p = [P(u, y, v) for v in (-hd, hd) for u, y in half]
            m.solid(colours[0], p, [tuple(range(k)), tuple(range(k, 2 * k))] + [(i, (i + 1) % k, (i + 1) % k + k, i + k) for i in range(k)])
            for s in (-1, 1):
                th_tiles(m, (P(s * uo, yo, -hd), P(s * uo, yo, hd), P(s * ui, yi, hd), P(s * ui, yi, -hd)), colours, P(0.0, yo - 5.0, 0.0))
                for e in (-1, 1):                                  # the bargeboards, gilded, along the gable's slopes
                    v0, v1 = sorted((e * (hd - 0.3), e * (hd + 0.22)))
                    p = [P(s * u, y, v) for v in (v0, v1) for u, y in ((uo + 0.1, yo - 0.25), (uo + 0.1, yo + 0.3), (ui, yi + 0.35), (ui, yi - 0.2))]
                    m.solid("gold", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
                    if horn:
                        th_horn(m, P, s * (uo + 0.05), yo + 0.2, e * hd, e, horn * 0.45, 0.11)
            for e in (-1, 1):                                      # the gable: gilded, its middle in the shadow of the carving
                m.face(gable, [P(u, y, e * (hd + 0.04)) for u, y in half], P(0.0, yo, 0.0))
                top = (yi - yo) * 0.72
                w0, w1 = uo * 0.72, ui * 0.72
                pts = [(-w0, yo + 0.15), (w0, yo + 0.15)] + ([(w1, yo + top), (-w1, yo + top)] if ui > 0 else [(0.0, yo + top)])
                if yi - yo > 1.6:
                    m.face(inner, [P(u, y, e * (hd + 0.08)) for u, y in pts], P(0.0, yo, 0.0))
        if horn:
            for e in (-1, 1):
                th_horn(m, P, 0.0, layers[-1][3] + lift + 0.2, e * hd, e, horn)


def th_column(m, P, u, v, y0, y1, s, mat="porcelain"):
    """A square column with a gilded foot and a lotus capital."""
    pbox(m, mat, P, u - s, u + s, y0, y1, v - s, v + s)
    pbox(m, "gold", P, u - s * 1.25, u + s * 1.25, y0, y0 + 0.5, v - s * 1.25, v + s * 1.25)
    pbox(m, "gold", P, u - s * 1.4, u + s * 1.4, y1 - 0.9, y1, v - s * 1.4, v + s * 1.4)


def th_window(m, P, u, y0, y1, hw, v, crown=1.6):
    """A gilded window or door under a crown-shaped point, facing out of a wall."""
    pbox(m, "gold", P, u - hw - 0.35, u + hw + 0.35, y0 - 0.2, y1 + 0.35, v - 0.1, v + 0.14)
    pane(m, "stone_shadow", P, u - hw, u + hw, y0, y1, v + 0.17)
    if crown:
        pgable(m, "gold", P, u - hw - 0.5, u + hw + 0.5, y1 + 0.35, y1 + 0.35 + crown, v - 0.1, v + 0.12)


def th_kiosk(m, x, z, y0, s, mat="porcelain"):
    """A small spired shelter on a gate or beside the steps."""
    sq_frustum(m, mat, x, z, s, s * 0.9, y0, y0 + 1.6 * s)
    sq_frustum(m, "gold", x, z, s * 1.2, s * 0.6, y0 + 1.6 * s, y0 + 2.4 * s)
    m.frustum("gold", x, z, s * 0.6, 0.0, y0 + 2.4 * s, y0 + 5.0 * s, seg=6)


# ---- the ordination hall ------------------------------------------------------------------------------------------------

PK_BLUE = ("roof_orange", "roof_yellow", "roof_blue")         # border, line and field of the ordination hall's roof
PK_GREEN = ("roof_orange", "roof_yellow", "roof_green")
PK_ORANGE = ("roof_green", "roof_yellow", "roof_orange")


def pk_ubosot_real(m):
    """The ordination hall, its long axis along Z and its front to +Z (the east)."""
    P = placer(0.0, 0.0, 0.0)
    w, l = PK_UBOSOT[1] / 2, PK_UBOSOT[2] / 2
    m.box("marble_white", -w, w, 0.0, 1.0, -l, l)
    for s in (-1, 1):                                                       # the low wall round the walk about the hall
        m.box("marble_white", *sorted((s * w, s * (w - 0.4))), 1.0, 1.9, -l, l)
        for a, b in ((2.6, w - 0.4),):
            for t in (-1, 1):
                m.box("marble_white", *sorted((t * a, t * b)), 1.0, 1.9, *sorted((s * l, s * (l - 0.4))))
    sq_frustum_rect(m, "marble_white", 0.0, 0.0, 12.2, 27.4, 11.9, 27.1, 0.0, 1.0, 2.0)
    m.box("gold", -8.75, 8.75, 1.9, 3.6, -21.75, 21.75)                      # the gilded base with its row of Garudas
    for s in (0.0, 180.0):
        Q = placer(0.0, 0.0, s)
        flight(m, "marble_white", Q, 2.4, 0.0, 2.0, 27.0, 28.8, 6)
        flight(m, "marble_white", Q, 2.4, 0.0, 1.0, l - 0.1, l + 1.4, 4)
        R = placer(0.0, 0.0, s + 90.0)
        for k in range(18):
            pane(m, "gold_dark", R, -20.6 + 2.42 * k - 0.62, -20.6 + 2.42 * k + 0.62, 2.3, 3.4, 8.79)
        for k in range(8):
            pane(m, "gold_dark", Q, -7.0 + 2.0 * k - 0.5, -7.0 + 2.0 * k + 0.5, 2.3, 3.4, 21.79)
    m.box("glass_gold", -8.3, 8.3, 3.6, 13.6, -21.3, 21.3)                    # walls of gilding and coloured glass
    for d in (0.0, 180.0):
        R = placer(0.0, 0.0, d + 90.0)
        for k in range(7):
            u = -18.0 + 6.0 * k
            th_window(m, R, u, 5.2, 9.0, 0.95, 8.3)
            if k < 6:
                pbox(m, "glass_blue", R, u + 2.6, u + 3.4, 3.6, 13.4, 8.2, 8.42)
        Q = placer(0.0, 0.0, d)
        for u, hw, top in ((-5.2, 0.95, 8.6), (0.0, 1.35, 9.8), (5.2, 0.95, 8.6)):
            th_window(m, Q, u, 3.6, top, hw, 21.3, 2.0)
    n = 0
    for s in (-1, 1):                                                       # forty-eight square columns round the hall
        for k in range(17):
            th_column(m, P, s * 11.0, -25.6 + 3.2 * k, 2.0, 13.4, 0.48)
            n += 1
        for k in range(7):
            th_column(m, P, -8.25 + 2.75 * k, s * 25.6, 2.0, 13.4, 0.48)
            n += 1
    assert n == 48
    m.box("gold_dark", -11.5, 11.5, 13.3, 13.9, -26.1, 26.1)
    th_skirt(m, P, 13.4, 28.4, 12.9, 9.6, 24.6, 15.6, PK_BLUE)
    th_roof(m, P, ((24.4, 0.0), (20.6, 1.1), (16.4, 2.2)),
            ((10.2, 15.5, 7.4, 17.7), (7.9, 17.6, 5.0, 20.4), (5.5, 20.3, 0.0, 26.4)), PK_BLUE, 2.6)


# ---- the golden chedi, the library and the pantheon ----------------------------------------------------------------------

def pk_chedi_real(m):
    """Phra Si Rattana Chedi, 15.8 m across (OSM) and 40 m high (estimate), standing on the raised terrace."""
    r = 7.9
    m.frustum("marble_white", 0.0, 0.0, r, r, 0.0, 2.2, seg=28)
    lathe(m, "gold", 0.0, 0.0, [(2.2, r - 0.3), (3.0, r - 0.3), (3.0, r - 0.7), (3.5, r - 0.7), (3.5, r - 0.9), (4.6, r - 0.9), (4.6, r - 1.4),
                                (5.2, r - 1.4), (5.6, r - 1.1), (6.1, r - 1.4), (6.7, r - 1.9), (7.1, r - 1.6), (7.6, r - 1.9), (8.2, r - 2.4),
                                (8.6, r - 2.1), (9.1, r - 2.4)], seg=28)
    lathe(m, "gold", 0.0, 0.0, [(9.1, 5.6), (9.6, 5.3), (11.0, 4.9), (13.0, 4.6), (15.0, 4.35), (16.6, 3.9), (17.8, 3.2), (18.6, 2.3), (19.0, 1.6)], seg=28)
    m.cbox("gold", 0.0, 0.0, 4.0, 4.0, 18.7, 20.6)                              # the square throne over the bell
    m.cbox("gold_dark", 0.0, 0.0, 4.5, 4.5, 20.6, 21.0)
    m.frustum("gold_dark", 0.0, 0.0, 1.0, 1.0, 21.0, 22.6, seg=12)
    for k in range(8):
        a = 2 * math.pi * k / 8
        m.frustum("gold", 1.45 * math.cos(a), 1.45 * math.sin(a), 0.2, 0.2, 21.0, 22.6, seg=5)
    y, rad = 22.6, 2.0
    for k in range(14):                                                      # the rings of the spire
        m.frustum("gold", 0.0, 0.0, rad, rad * 0.94, y, y + 0.42, seg=16)
        m.frustum("gold_dark", 0.0, 0.0, rad * 0.8, rad * 0.8, y + 0.42, y + 0.62, seg=12)
        y, rad = y + 0.62, rad * 0.905
    lathe(m, "gold", 0.0, 0.0, [(y, 0.45), (36.0, 0.3), (36.6, 0.5), (37.2, 0.28), (40.0, 0.0)], seg=10)
    for k in range(4):                                                       # the porches at the four quarters, each with a little chedi on it
        P = placer(0.0, 0.0, 90.0 * k)
        pbox(m, "marble_white", P, -1.3, 1.3, 0.0, 1.9, r - 0.6, r + 0.9)
        flight(m, "marble_white", P, 1.3, 1.8, 2.9, r - 0.6, r + 0.9, 3)
        pbox(m, "gold", P, -1.5, 1.5, 2.2, 6.6, 4.6, r - 0.4)
        pane(m, "stone_shadow", P, -0.8, 0.8, 2.9, 5.6, r - 0.36)
        pgable(m, "gold", P, -1.9, 1.9, 6.6, 8.9, 4.6, r - 0.2)
        pgable(m, "gold_dark", P, -1.1, 1.1, 6.8, 8.2, r - 0.3, r - 0.14)
        x, _, z = P(0.0, 0.0, 6.1)
        lathe(m, "gold", x, z, [(7.2, 0.9), (8.6, 0.8), (9.3, 0.35), (12.2, 0.0)], seg=8)


def pk_mondop_real(m):
    """The Phra Mondop: a square library behind twenty columns, its roof seven small tiers and a tapering spire, 30 m (estimate)."""
    h = 7.0
    sq_frustum(m, "marble_white", 0.0, 0.0, h, h, 0.0, 2.4)
    sq_frustum(m, "marble_white", 0.0, 0.0, h - 0.6, h - 0.8, 2.4, 3.6)
    sq_frustum(m, "gold", 0.0, 0.0, 4.6, 4.5, 3.6, 4.6)
    sq_frustum(m, "glass_green", 0.0, 0.0, 4.2, 4.2, 4.6, 12.4)
    for k in range(4):
        Q = placer(0.0, 0.0, 90.0 * k)
        pbox(m, "marble_white", Q, -1.5, 1.5, 0.0, 1.9, 6.2, 8.2)
        flight(m, "marble_white", Q, 1.5, 1.8, 3.6, 6.2, 8.2, 5)
        th_window(m, Q, 0.0, 4.6, 9.0, 1.0, 4.2, 2.4)
        for s in (-1, 1):
            pbox(m, "gold", Q, *sorted((s * 3.6, s * 4.25)), 4.6, 12.4, 4.1, 4.3)
            for u in (1.9, 3.0):
                pane(m, "gold", Q, s * u - 0.18, s * u + 0.18, 5.4, 11.6, 4.24)
        for i in range(5):
            th_column(m, Q, -5.6 + 2.24 * i, 5.6, 3.6, 12.6, 0.32)
    m.cbox("gold_dark", 0.0, 0.0, 12.2, 12.2, 12.4, 12.9)
    y, half = 12.6, 7.1
    for k in range(7):                                                       # the tiers, each with small gilded points along its edge
        rise = 1.35 - 0.09 * k
        nxt = half * 0.80
        m.cbox("gold_dark", 0.0, 0.0, 2 * half, 2 * half, y, y + 0.35)
        sq_frustum(m, "gold", 0.0, 0.0, half - 0.05, nxt * 0.96, y + 0.35, y + rise)
        for j in range(4):
            Q = placer(0.0, 0.0, 90.0 * j)
            c = half * 0.28
            pgable(m, "roof_green", Q, -c, c, y + 0.35, y + rise + 0.5, half - 0.9, half - 0.02)
            th_horn(m, placer(0.0, 0.0, 90.0 * j + 45.0), 0.0, y + 0.4, half * 1.40, 1, 1.0 - 0.07 * k, 0.12)
        y, half = y + rise, nxt
    lathe(m, "gold", 0.0, 0.0, [(y, 1.45), (y + 1.0, 1.2), (y + 1.0, 1.45), (y + 1.4, 1.0), (y + 3.0, 0.62), (y + 3.2, 0.8), (y + 3.6, 0.5), (26.5, 0.22),
                                (26.8, 0.36), (27.2, 0.16), (30.0, 0.0)], seg=10)


def pk_golden(m, x, z, y0):
    """One of the two golden chedis: a square marble base 8.5 m wide, redented tiers of gilded copper and a ringed spire, 16 m tall."""
    sq_frustum(m, "marble_white", x, z, 4.25, 4.25, 0.0, y0 + 1.6)
    y, half = y0 + 1.6, 3.5
    for k in range(4):
        for a, b in ((1.0, 0.74), (0.74, 1.0), (0.88, 0.88)):
            m.box("gold", x - half * a, x + half * a, y, y + 1.0, z - half * b, z + half * b)
        m.box("gold_dark", x - half * 0.93, x + half * 0.93, y + 1.0, y + 1.25, z - half * 0.70, z + half * 0.70)
        m.box("gold_dark", x - half * 0.70, x + half * 0.70, y + 1.0, y + 1.25, z - half * 0.93, z + half * 0.93)
        y, half = y + 1.25, half * 0.80
    lathe(m, "gold", x, z, [(y, 1.55), (y + 0.8, 1.45), (y + 1.7, 1.0), (y + 2.2, 0.5), (y + 2.2, 0.8), (y + 2.6, 0.7)], seg=12)
    top = y0 + 16.0
    y += 2.6
    for k in range(6):
        r = 0.72 * (1.0 - 0.13 * k)
        m.frustum("gold", x, z, r, r * 0.72, y, y + 0.55, seg=10)
        y += 0.55
    m.frustum("gold", x, z, 0.18, 0.0, y, top, seg=6)


def pk_prasat_real(m):
    """Prasat Phra Thep Bidon: a cross of four halls in blue tiles under green roofs, and a prang over the crossing; the two golden chedis
    stand before it. Drawn about the crossing, its front to +Z."""
    (p, w, l, b) = PK_PRASAT
    x0, z0 = pk_at(p)
    base = 1.8                                                              # it stands on the raised terrace
    for k, (half, dy) in enumerate(((l / 2, 0.0), (w / 2, 0.02))):
        P = placer(0.0, 0.0, 90.0 * k)
        pbox(m, "marble_white", P, -7.6 - dy, 7.6 + dy, 0.0, base + 1.2 + dy, -half, half)
        pbox(m, "marble_white", P, -7.0 - dy, 7.0 + dy, base, base + 2.2 + dy, -half + 1.2, half - 1.2)
        pbox(m, "tile_blue", P, -4.9 - dy, 4.9 + dy, base + 2.2, 13.6 + dy, -half + 3.6, half - 3.6)
        for e in (0.0, 180.0):
            Q = placer(0.0, 0.0, 90.0 * k + e)
            pbox(m, "marble_white", Q, -2.2, 2.2, 0.0, base + 0.1, half - 1.3, half + 1.0)
            flight(m, "marble_white", Q, 2.2, base, base + 2.2, half - 1.3, half + 1.0, 5)
            th_window(m, Q, 0.0, base + 2.2, 9.6, 1.35, half - 3.6, 3.0)
            for s in (-1, 1):
                th_window(m, Q, s * 3.4, base + 3.4, 7.8, 0.6, half - 3.6, 1.6)
                for u in (2.6, 6.2):                                        # the porch's columns
                    th_column(m, Q, s * u, half - 1.7, base + 2.2, 13.2, 0.38)
                for v in (half - 5.2, half - 8.6):
                    th_column(m, Q, s * 6.2, v, base + 2.2, 13.2, 0.38)
                R = placer(0.0, 0.0, 90.0 * k + e + s * 90.0)
                th_window(m, R, -s * (half - 6.8), base + 3.4, 8.2, 0.7, 4.92, 1.6)
        th_skirt(m, P, 8.3, half - 0.3, 13.0 + dy, 6.0, half - 2.9, 15.0 + dy, PK_GREEN, 0.5)
        th_roof(m, P, ((half - 2.8, dy), (half - 5.2, 1.2 + dy), (half - 7.6, 2.4 + dy)),
                ((6.5, 14.9, 4.4, 16.9), (4.8, 16.8, 0.0, 21.8)), PK_GREEN, 2.2)
    # the tower: a square stage in the crossing of the ridges, then the prang's rings
    sq_frustum(m, "gold", 0.0, 0.0, 3.6, 3.3, 20.0, 25.2)
    for k in range(4):
        P = placer(0.0, 0.0, 90.0 * k)
        pgable(m, "gold", P, -2.2, 2.2, 23.4, 27.0, 2.6, 3.9)
        pgable(m, "gold_dark", P, -1.3, 1.3, 23.6, 25.9, 3.8, 3.96)
    y, r = 25.2, 3.2
    for k in range(8):
        n = r * (0.965 - 0.028 * k)
        m.frustum("porcelain", 0.0, 0.0, r, n, y, y + 0.95, seg=12)
        m.frustum("gold", 0.0, 0.0, n * 1.05, n * 0.95, y + 0.95, y + 1.35, seg=12)
        y, r = y + 1.35, n * 0.97
    lathe(m, "gold", 0.0, 0.0, [(y, r), (y + 0.8, r * 0.75), (y + 1.2, r * 0.3), (y + 2.6, 0.16)], seg=10)
    m.frustum("gold", 0.0, 0.0, 0.16, 0.0, y + 2.6, PK_H, seg=6)
    d = PK_PRASAT[3] - PK_HEADING
    c, s = math.cos(math.radians(d)), math.sin(math.radians(d))
    for q in PK_GOLDEN:
        x, z = pk_at(q)
        x, z = x - x0, z - z0
        pk_golden(m, x * c - z * s, x * s + z * c, base)


# ---- the painted gallery, the terrace, the prangs and the northern halls, all in the grounds' frame ------------------------

def pk_cloister(m, pts, width):
    """The gallery of the Ramakien paintings: a wall outside, the paintings on it, square columns towards the court, and an orange roof."""
    n = len(pts)
    wall, eave, ridge = 4.6, 4.4, 7.4
    area = math.fsum(pts[i][0] * pts[(i + 1) % n][1] - pts[(i + 1) % n][0] * pts[i][1] for i in range(n)) / 2
    side = 1.0 if area > 0 else -1.0
    turns = []
    for i in range(n):
        (ax, az), (bx, bz), (cx, cz) = pts[i], pts[(i + 1) % n], pts[(i + 2) % n]
        turns.append(((bx - ax) * (cz - bz) - (bz - az) * (cx - bx)) * side > 0)          # True: the gallery runs on round the corner at b
    for i in range(n):
        (ax, az), (bx, bz) = pts[i], pts[(i + 1) % n]
        length = math.hypot(bx - ax, bz - az)
        if length < 0.5:
            continue
        dx, dz = (bx - ax) / length, (bz - az) / length
        nx, nz = side * dz, -side * dx
        after = width if turns[i] else 0.0
        before = width if turns[i - 1] else 0.0
        P = lambda u, y, v: (ax + dx * u + nx * v, y, az + dz * u + nz * v)              # u along the side, v out from the court
        pbox(m, "marble_white", P, -0.2, length + after, 0.0, 0.7, -0.3, width)
        pbox(m, "whitewash", P, -before, length + after, 0.0, wall, width - 0.7, width)
        th_mural = [P(u, y, width - 0.74) for u, y in ((-0.0, 1.5), (length, 1.5), (length, 3.9), (-0.0, 3.9))]
        m.face("mural", th_mural, P(length / 2, 2.5, width))
        if length > 7.0:
            k = max(2, int(round(length / 4.2)))
            for j in range(k + 1):
                u = 0.35 + (length - 0.7) * j / k
                pbox(m, "whitewash", P, u - 0.28, u + 0.28, 0.7, eave, 0.05, 0.61)
        o = 0.7
        a, b = 0.0, length + after
        p = [P(a, eave - 0.25, -o), P(b, eave - 0.25, -o), P(b, eave - 0.25, width + o), P(a, eave - 0.25, width + o),
             P(a, eave, -o), P(b, eave, -o), P(b, eave, width + o), P(a, eave, width + o), P(a, ridge, width / 2), P(b, ridge, width / 2)]
        m.solid("roof_green", p, [(0, 1, 2, 3), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7), (4, 5, 9, 8), (7, 6, 9, 8), (4, 7, 8), (5, 6, 9)])
        ref = P(length / 2, 0.0, width / 2)
        for v in (-o, width + o):
            quad = (P(a, eave, v), P(b, eave, v), P(b, ridge, width / 2), P(a, ridge, width / 2))
            th_overlay(m, "roof_orange", quad, 0.45, 0.05, ref)
        pbox(m, "whitewash", P, a, b, ridge - 0.25, ridge + 0.2, width / 2 - 0.18, width / 2 + 0.18)


def pk_gate(m, x, z, deg, hw=4.6, hd=5.0):
    """A gate of the gallery: a raised hall with a gilded gable to the court and to the outside."""
    P = placer(x, z, deg)
    pbox(m, "whitewash", P, -hw + 0.8, hw - 0.8, 0.0, 7.2, -hd + 0.8, hd - 0.8)
    for d in (0.0, 180.0):
        Q = placer(x, z, deg + d)
        th_window(m, Q, 0.0, 0.2, 4.8, 1.5, hd - 0.8, 1.7)
        for s in (-1, 1):
            th_column(m, Q, s * (hw - 1.0), hd - 0.4, 0.0, 7.0, 0.3)
    th_roof(m, P, ((hd + 0.6, 0.0), (hd - 1.4, 0.8)), ((hw + 0.6, 7.0, 2.6, 9.0), (3.1, 8.9, 0.0, 12.4)), PK_ORANGE, 1.6)


def pk_gallery_real(m):
    court = [pk_at(p) for p in PK_COURT]
    ring_prism(m, "granite", -24.0, -26.0, court, -0.1, 0.12)                               # the court's paving
    pk_cloister(m, court, PK_GALLERY)
    pk_gate(m, -15.3, -71.7, 0.0)                                                         # the west front, and the east one before the pantheon
    pk_gate(m, -12.4, 59.7, 0.0)
    x, z, hw, hd, deg, h = PK_TERRACE
    T = placer(x, z, deg)
    pbox(m, "marble_white", T, -hw, hw, 0.0, h, -hd, hd)
    pbox(m, "granite", T, -hw + 0.8, hw - 0.8, h - 0.2, h + 0.05, -hd + 0.8, hd - 0.8)
    stairs = ((0.0, hd, hw, (-13.0, 0.0, 13.0)), (180.0, hd, hw, (0.0,)), (90.0, hw, hd, (-16.0,)), (270.0, hw, hd, (16.0,)))
    for d, out, half, us in stairs:                                                     # six flights of steps, and the wall between them
        Q = placer(x, z, deg + d)
        u0 = -half
        for u in us + (half + 2.0,):
            pbox(m, "marble_white", Q, u0, min(u - 2.0, half), h, h + 1.0, out - 0.4, out)
            if u < half:
                flight(m, "marble_white", Q, 2.0, 0.0, h, out - 0.1, out + 2.4, 5)
                for s in (-1, 1):
                    kx, _, kz = Q(u, 0.0, out)
                    qx, _, qz = Q(u + s * 2.35, 0.0, out - 0.3)
                    th_kiosk(m, qx, qz, h + 0.9, 0.38)
            u0 = u + 2.0
    # the belfry: an octagonal foot, a porch on each side and a spire like the library's, all in coloured porcelain (heights: estimates)
    x, z = PK_BELFRY
    m.frustum("marble_white", x, z, 4.6, 4.6, 0.0, 1.0, seg=8)
    m.frustum("porcelain", x, z, 4.0, 3.4, 1.0, 6.4, seg=8)
    m.frustum("porcelain_pink", x, z, 3.7, 3.7, 6.4, 6.9, seg=8)
    for k in range(4):
        Q = placer(x, z, 90.0 * k)
        pbox(m, "porcelain", Q, -1.5, 1.5, 1.0, 5.2, 2.6, 4.2)
        pane(m, "stone_shadow", Q, -0.8, 0.8, 1.0, 4.4, 4.23)
        pgable(m, "porcelain_pink", Q, -1.8, 1.8, 5.2, 7.2, 2.6, 4.35)
        for s in (-1, 1):
            th_column(m, Q, s * 2.2, 2.2, 6.9, 11.0, 0.24)
    m.frustum("bronze", x, z, 0.9, 0.55, 8.4, 10.0, seg=10)
    m.frustum("bronze", x, z, 0.1, 0.1, 9.9, 11.0, seg=5)
    y, half = 10.8, 3.4
    for k in range(5):
        m.cbox("roof_green", x, z, 2 * half, 2 * half, y, y + 0.3)
        sq_frustum(m, "porcelain", x, z, half - 0.05, half * 0.74, y + 0.3, y + 1.1)
        y, half = y + 1.1, half * 0.78
    lathe(m, "gold", x, z, [(y, 0.95), (y + 1.2, 0.5), (y + 1.4, 0.65), (y + 1.8, 0.3), (y + 5.0, 0.0)], seg=8)
    # the Ho Phra Khanthararat: a small hall in the south-east corner with a porch and a prang for its spire (heights: estimates)
    x, z = PK_KHANTHARARAT
    P = placer(x, z, 0.0)
    pbox(m, "marble_white", P, -4.2, 4.2, 0.0, 1.1, -4.6, 4.6)
    pbox(m, "tile_blue", P, -2.7, 2.7, 1.1, 6.6, -3.0, 3.0)
    for d in (0.0, 180.0, 90.0, 270.0):
        Q = placer(x, z, d)
        th_window(m, Q, 0.0, 1.6, 4.2, 0.6, 3.0 if d in (0.0, 180.0) else 2.7, 1.0)
        for s in (-1, 1):
            th_column(m, Q, s * 2.9, 3.4 if d in (0.0, 180.0) else 2.9, 1.1, 6.6, 0.22)
    for k in range(2):
        th_roof(m, placer(x, z, 90.0 * k), ((4.4, 0.02 * k), (3.0, 0.7 + 0.02 * k)), ((3.9, 6.5, 2.3, 7.9), (2.6, 7.8, 0.0, 10.4)), PK_GREEN, 1.2)
    lathe(m, "porcelain", x, z, [(10.4, 1.2), (11.6, 1.2), (12.6, 1.12), (13.6, 0.95), (14.4, 0.65), (14.9, 0.25)], seg=10)
    m.frustum("gold", x, z, 0.12, 0.0, 14.8, 16.4, seg=5)


def pk_prangs_real(m):
    """The eight prangs, from the north to the south, each in the porcelain of its own colour; two of them stand inside the gallery."""
    for (q, mat) in zip(PK_PRANGS, PK_PRANG_COLOURS):
        x, z = pk_at(q)
        m.frustum("marble_white", x, z, 4.7, 4.7, 0.0, 0.9, seg=8)
        y, r = 0.9, 4.2
        for k in range(3):                                                   # the octagonal foot: three mouldings
            m.frustum(mat, x, z, r, r * 0.93, y, y + 1.3, seg=8)
            m.frustum("porcelain", x, z, r * 0.98, r * 0.98, y + 1.3, y + 1.6, seg=8)
            y, r = y + 1.6, r * 0.86
        m.frustum(mat, x, z, r, r * 0.95, y, y + 3.0, seg=8)                      # the body, with a niche on each quarter
        for k in range(4):
            P = placer(x, z, 90.0 * k)
            pbox(m, "porcelain", P, -0.85, 0.85, y, y + 2.4, r * 0.6, r * 0.98 + 0.12)
            pane(m, "stone_shadow", P, -0.45, 0.45, y + 0.3, y + 1.9, r * 0.98 + 0.15)
            pgable(m, "porcelain", P, -1.1, 1.1, y + 2.4, y + 3.8, r * 0.6, r * 0.98 + 0.18)
        y += 3.0
        r *= 0.98
        for k in range(7):                                                   # the tower's rings, swelling and then closing to a round top
            n = r * (0.975 - 0.022 * k)
            m.frustum(mat, x, z, r, n, y, y + 1.32, seg=12)
            m.frustum("porcelain", x, z, n * 1.04, n * 0.97, y + 1.32, y + 1.6, seg=12)
            y, r = y + 1.6, n * 0.985
        lathe(m, mat, x, z, [(y, r), (y + 0.7, r * 0.78), (y + 1.1, r * 0.35)], seg=12)
        m.frustum("gold", x, z, 0.14, 0.05, y + 1.0, y + 2.2, seg=5)
        for k in range(2):                                                   # the gilded trident on its top
            m.cbox("gold", x, z, 0.12 if k else 1.1, 1.1 if k else 0.12, y + 1.6, y + 1.75)


def pk_hall(m, x, z, w, l, deg, wall, layers, colours, sections):
    """A hall on a low marble base with square columns along its sides."""
    P = placer(x, z, deg)
    hw, hl = w / 2, l / 2
    pbox(m, "marble_white", P, -hw, hw, 0.0, 1.0, -hl, hl)
    pbox(m, "whitewash", P, -hw + 2.2, hw - 2.2, 1.0, wall, -hl + 2.6, hl - 2.6)
    n = max(3, int(round((l - 2.0) / 3.4)))
    for s in (-1, 1):
        R = placer(x, z, deg + s * 90.0)
        for k in range(n + 1):
            th_column(m, P, s * (hw - 0.8), (-hl + 1.0) + (l - 2.0) * k / n, 1.0, wall, 0.32)
        for k in range(n - 2):
            th_window(m, R, (k - (n - 3) / 2) * (l - 7.0) / max(1, n - 2), 2.0, 4.6, 0.65, hw - 2.2, 1.0)
        Q = placer(x, z, deg + (0.0 if s > 0 else 180.0))
        flight(m, "marble_white", Q, 1.8, 0.0, 1.0, hl - 0.1, hl + 1.2, 3)
        th_window(m, Q, 0.0, 1.0, 4.8, 1.0, hl - 2.6, 1.5)
        for u in (-1, 1):
            th_column(m, Q, u * (hw * 0.34), hl - 0.8, 1.0, wall, 0.32)
    th_skirt(m, P, hw + 0.7, hl + 0.7, wall - 0.2, hw - 1.4, hl - 1.4, wall + 1.3, colours, 0.4)
    th_roof(m, P, sections, layers, colours, 1.8)


def pk_halls_real(m):
    (q, w, l, b, _) = PK_HALLS[0]                                                # Ho Phra Nak, green and orange
    x, z = pk_at(q)
    pk_hall(m, x, z, w, l, b - PK_HEADING, 6.4, ((4.7, 7.6, 3.0, 9.1), (3.4, 9.0, 0.0, 13.0)), PK_GREEN, ((l / 2 - 1.4, 0.0), (l / 2 - 4.0, 0.8)))
    (q, w, l, b, _) = PK_HALLS[1]                                                # Ho Monthian Tham, orange and yellow, in four levels
    x, z = pk_at(q)
    pk_hall(m, x, z, w, l, b - PK_HEADING, 7.0, ((7.7, 8.2, 5.4, 10.0), (5.9, 9.9, 3.6, 12.1), (4.0, 12.0, 0.0, 16.4)),
            ("roof_yellow", "roof_green", "roof_orange"), ((l / 2 - 1.4, 0.0), (l / 2 - 4.4, 0.9), (l / 2 - 7.4, 1.8)))
    # the Wihan Yot: a cross on plan under a crown-shaped spire, all in porcelain
    (q, w, l, b, _) = PK_HALLS[2]
    x, z = pk_at(q)
    d = b - PK_HEADING
    for k, (hw, half) in enumerate(((3.6, w / 2), (4.0, l / 2))):
        P = placer(x, z, d + (90.0 if k == 0 else 0.0))
        pbox(m, "marble_white", P, -hw - 0.9, hw + 0.9, 0.0, 1.0 + 0.02 * k, -half, half)
        pbox(m, "porcelain", P, -hw, hw, 1.0, 6.4 + 0.02 * k, -half + 1.0, half - 1.0)
        for e in (0.0, 180.0):
            Q = placer(x, z, d + (90.0 if k == 0 else 0.0) + e)
            flight(m, "marble_white", Q, 1.4, 0.0, 1.0, half - 0.1, half + 1.0, 3)
            th_window(m, Q, 0.0, 1.0, 4.4, 0.9, half - 1.0, 1.4)
            for s in (-1, 1):
                pbox(m, "porcelain_pink", Q, *sorted((s * (hw - 0.5), s * (hw + 0.08))), 1.0, 6.3, half - 1.5, half - 0.92)
        th_roof(m, P, ((half + 0.1, 0.02 * k), (half - 1.8, 0.8 + 0.02 * k)), ((hw + 0.9, 6.3, 2.2, 8.0), (2.6, 7.9, 0.0, 10.8)), PK_GREEN, 1.4)
    y, r = 10.2, 2.5
    for k, mat in enumerate(("porcelain", "porcelain_pink", "porcelain", "porcelain_green", "porcelain")):
        m.frustum(mat, x, z, r, r * 0.86, y, y + 1.0, seg=12)
        m.frustum("gold", x, z, r * 0.95, r * 0.95, y + 1.0, y + 1.2, seg=12)
        y, r = y + 1.2, r * 0.80
    lathe(m, "gold", x, z, [(y, r), (y + 0.8, r * 0.5), (y + 0.9, r * 0.65), (y + 1.4, r * 0.3), (y + 4.0, 0.0)], seg=10)


PK_PRANG_COLOURS = ("porcelain", "porcelain_blue", "porcelain_pink", "porcelain_green", "porcelain_purple", "porcelain_sky", "porcelain_red",
                    "porcelain_yellow")


def pk_piece(pid, name, description, real_name, place, heading, osm, real, jobs, storeys=1):
    """A building of the temple, or a part of its grounds drawn about their middle."""
    def full(m):
        real(m)
        finish(m, pid)

    lat, lon = origin_at(full, pid, place[0], place[1], heading)
    landmark(pid, name, description, real_name, dict(latitude=lat, longitude=lon, heading_deg=heading, osm=osm),
             storeys=storeys, jobs=jobs, basement_levels=0, depth_m=4.0)(full)


pk_piece(PK_ID, "Hall of the Emerald Buddha",
         "The ordination hall of the Temple of the Emerald Buddha in Bangkok, begun in 1783: walls of gilding and coloured glass behind "
         "forty-eight square columns, under three tiers of blue, yellow and orange roofs. The Emerald Buddha sits inside.",
         "Phra Ubosot", PK_UBOSOT[0], PK_UBOSOT[3], "way/23482983", pk_ubosot_real, 120)
pk_piece("wat-phra-kaew-chedi", "Phra Si Rattana Chedi",
         "The golden bell-shaped chedi of the Temple of the Emerald Buddha, built in 1855 and later covered in gold tiles, under a ringed spire.",
         "Phra Si Rattana Chedi", PK_CHEDI, PK_MONDOP[3], "way/23482988", pk_chedi_real, 0)
pk_piece("wat-phra-kaew-mondop", "Phra Mondop",
         "The library of the Temple of the Emerald Buddha: a square hall of green glass and gold behind twenty columns, its roof in small tiers "
         "under a tapering spire.",
         "Phra Mondop", PK_MONDOP[0], PK_MONDOP[3], "way/23482989", pk_mondop_real, 10)
pk_piece("wat-phra-kaew-pantheon", "Royal Pantheon",
         "Prasat Phra Thep Bidon, the royal pantheon of the Temple of the Emerald Buddha: four halls in blue tiles under green and orange roofs, "
         "crossed under a tall prang, with two golden chedis before them.",
         "Prasat Phra Thep Bidon", PK_PRASAT[0], PK_PRASAT[3], "way/23482990", pk_prasat_real, 20)
pk_piece("wat-phra-kaew-gallery", "Ramakien Gallery",
         "The gallery round the Temple of the Emerald Buddha, painted along its whole length with the story of the Ramakien, with its gates, its "
         "court, the raised marble terrace, the belfry and a small chapel in the corner.",
         "Phra Rabiang", (PK_LAT, PK_LON), PK_HEADING, "relation/10124", pk_gallery_real, 40)
pk_piece("wat-phra-kaew-prangs", "Eight Prangs of Wat Phra Kaew",
         "Eight slender towers in a row before the Temple of the Emerald Buddha, each in porcelain of its own colour.",
         "Phra Atsada Maha Chedi", (PK_LAT, PK_LON), PK_HEADING, "way/23482991", pk_prangs_real, 0)
pk_piece("wat-phra-kaew-halls", "Northern Halls of Wat Phra Kaew",
         "The three buildings along the north side of the Temple of the Emerald Buddha: the scripture hall, the Wihan Yot under its porcelain "
         "crown and the mausoleum Ho Phra Nak.",
         "Ho Phra Monthian Tham", (PK_LAT, PK_LON), PK_HEADING, "way/23482986", pk_halls_real, 10)

# OSM opening_hours 08:30-16:30 daily; the ticket (in euros), for the whole temple, and the capacities, 8,000 together, are estimates.
attraction(PK_ID, "landmark", 3500, 8.5, 16.5, "daily", 15, 120, True)
attraction("wat-phra-kaew-chedi", "landmark", 500, 8.5, 16.5, "daily", 0, 15, True)
attraction("wat-phra-kaew-mondop", "landmark", 500, 8.5, 16.5, "daily", 0, 15, True)
attraction("wat-phra-kaew-pantheon", "landmark", 1000, 8.5, 16.5, "daily", 0, 20, True)
attraction("wat-phra-kaew-gallery", "landmark", 2000, 8.5, 16.5, "daily", 0, 45, True)
attraction("wat-phra-kaew-halls", "landmark", 500, 8.5, 16.5, "daily", 0, 15, True)

PACK["sites"] = {PK_ID: {
    "name": "Wat Phra Kaew", "real_name": "Wat Phra Kaew", "main": PK_ID,
    "description": "The Temple of the Emerald Buddha, in the grounds of the Grand Palace in Bangkok: the hall of the Emerald Buddha, the golden chedi, the library "
                   "and the pantheon on their raised terrace, the halls to the north and a row of eight prangs, round the painted gallery's court.",
    "pieces": ["wat-phra-kaew-gallery", PK_ID, "wat-phra-kaew-chedi", "wat-phra-kaew-mondop", "wat-phra-kaew-pantheon", "wat-phra-kaew-halls",
               "wat-phra-kaew-prangs"], "ground": "pad"}}


# =============================================================================
# Cristo Rei of Dili (rights: model stylised from published overall dimensions only)
# =============================================================================

CRD_ID = "cristo-rei-of-dili"
CRD_LAT, CRD_LON = -8.5207017, 125.608143    # the statue (OSM node 503791961)
CRD_DILI = (-8.5536809, 125.5784093)         # Dili (OSM node 262310617, place=city)
CRD_HEADING = round(bearing((CRD_LAT, CRD_LON), CRD_DILI), 2)   # it faces the city (estimate)
CRD_PLATFORM = ((-8.5206264, 125.6081884), 18.2)                # the round summit platform (OSM way 253623227)
CRD_H = 27.0                                 # OSM height (Wikidata has none)


def cristo_dili_real(m):
    (p, r) = CRD_PLATFORM
    px, pz = local((CRD_LAT, CRD_LON), CRD_HEADING, p)
    m.frustum("paving", px, pz, r, r, 0.0, 0.4, seg=24)
    # the plinth and the globe (estimates)
    m.frustum("concrete_light", 0.0, 0.0, 3.0, 3.0, 0.4, 2.4, seg=12)
    m.ellipsoid("copper", 0.0, 5.6, 0.0, 3.6, 3.6, 3.6, seg=12, rings=6)
    # the robed figure, its arms held out, to the 27 m
    m.frustum("copper", 0.0, 0.0, 1.9, 1.5, 9.0, 19.5, seg=10, rz0=1.6, rz1=1.2)
    m.frustum("copper", 0.0, 0.0, 1.5, 1.7, 19.5, 22.5, seg=10, rz0=1.2, rz1=1.2)
    m.frustum("copper", 0.0, 0.0, 1.7, 1.1, 22.5, 23.5, seg=10, rz0=1.2, rz1=0.9)
    m.frustum("copper", 0.0, 0.0, 0.5, 0.5, 23.5, 24.4, seg=8)
    m.ellipsoid("copper", 0.0, CRD_H - 1.4, 0.1, 1.0, 1.4, 1.1, seg=10, rings=5)
    for s in (-1, 1):
        m.beam("copper", (s * 1.4, 22.8, 0.0), (s * 7.0, 24.2, 0.6), 0.9)


def cristo_dili_build(m):
    cristo_dili_real(m)
    finish(m, CRD_ID)


CRD_LAT2, CRD_LON2 = origin_at(cristo_dili_build, CRD_ID, CRD_LAT, CRD_LON, CRD_HEADING)


@landmark(
    CRD_ID, "Cristo Rei of Dili",
    "The copper statue of Christ standing on a globe on a headland north-east of Dili, finished in 1996: 27 m high, its arms "
    "held out towards the city, reached by a stairway up the headland." + REPLICA,
    "Cristo Rei of Dili",
    dict(latitude=CRD_LAT2, longitude=CRD_LON2, heading_deg=CRD_HEADING, osm="node/503791961"),
    storeys=1, jobs=0, basement_levels=0, depth_m=2.0)
def cristo_dili(m):
    cristo_dili_build(m)


# Free and always open (an estimate); OSM capacity:persons 50-100.
attraction(CRD_ID, "landmark", 100, 0, 24, "daily", 0, 45, True)


# =============================================================================
# Shapes for the temples, churches and the mosque of the second batch
# =============================================================================

def at_place(lat, lon, heading, x, z):
    """The point x metres to the right of the heading and z metres along it from (lat, lon)."""
    h = math.radians(heading)
    return move(lat, lon, x * math.cos(h) + z * math.sin(h), -x * math.sin(h) + z * math.cos(h))


def vault(m, mat, P, hw, y0, rise, v0, v1, seg=6):
    """A round roof in a placer's frame: 2 hw wide, y0 to y0 + rise, along v0..v1."""
    ring = [(hw * math.cos(math.pi * k / seg), y0 + rise * math.sin(math.pi * k / seg)) for k in range(seg + 1)]
    n = seg + 1
    p = [P(u, y, v0) for u, y in ring] + [P(u, y, v1) for u, y in ring]
    m.solid(mat, p, [tuple(range(n)), tuple(range(n, 2 * n))] + [(k, (k + 1) % n, n + (k + 1) % n, n + k) for k in range(n)])


def redented(steps):
    """The outline of a square plan stepped in at its corners, from [(h, w), ...]: a side at h as far as w each side
    of the axis, the last with w = h. Clockwise from the front's middle, symmetric four ways."""
    octant = []
    for k, (h, w) in enumerate(steps):
        if k:
            octant.append((steps[k - 1][1], h))
        octant.append((w, h))
    quarter = octant + [(z, x) for x, z in reversed(octant[:-1])]
    out = []
    for q in range(4):
        for x, z in quarter:
            for _ in range(q):
                x, z = z, -x
            out.append((x, z))
    return out


# =============================================================================
# Angkor Wat
# =============================================================================

AW_ID = "angkor-wat"
AW_LAT, AW_LON = 13.4124514, 103.8669357     # the central tower (OSM way 886790444), the point the model is drawn about
AW_HEADING = 270.5                           # its front faces west; the galleries' axes in OSM
AW_H = 62.0                                  # the central tower's top (OSM height; none in Wikidata)
AW_L1 = (-84.9, 86.9, -87.8, 114.3)          # the outer gallery's lines: x south and north, z east and west (OSM)
AW_L2 = (-46.4, 49.7, -49.8, 65.0)           # the second gallery's
AW_L3 = (-25.1, 26.0, -24.3, 25.5)           # the upper gallery's
AW_Y1, AW_Y2, AW_Y3 = 4.0, 11.0, 23.0        # the three galleries' floors (OSM min_height)
AW_COURT = 10.0                              # the second level's paving (estimate)
AW_CLOISTER_X = (-22.8, 0.9, 24.5)           # the cruciform cloister's three long galleries, and the cross one at z
AW_CLOISTER_Z = 89.1
AW_TERRACE = (138.4, 175.0, 157.0)           # the cruciform terrace: its ends and the middle of its arms
AW_CORNERS = [(-23.9, -24.4), (26.1, -24.1), (-25.0, 25.6), (26.0, 25.6)]    # the corner towers (OSM)
AW_CORNER_PROFILE = [(26.0, 6.6), (29.0, 6.45), (34.5, 5.05), (38.5, 3.4), (41.5, 1.95), (43.0, 0.4)]
AW_CENTRE_PROFILE = [(39.0, 8.0), (43.0, 7.4), (50.0, 5.9), (55.5, 3.9), (60.0, 1.95), (AW_H, 0.4)]


def aw_gallery(m, P, v0, v1, y0, wall=4.0, rise=2.0, aisles=(), windows=()):
    """A gallery along v0..v1 in a placer's frame: a wall 4 m wide under a stone vault; aisles: the sides (u = -1 or 1)
    with a colonnade under a half roof; windows: the sides with blind windows."""
    pbox(m, "sandstone", P, -2.0, 2.0, y0, y0 + wall, v0, v1)
    vault(m, "sandstone_dark", P, 2.25, y0 + wall, rise, v0, v1)
    n = max(1, int(round((v1 - v0) / 3.2)))
    for s in aisles:
        a, b = s * 2.0, s * 4.1
        p = [P(a, y0 + 2.7, v0), P(b, y0 + 2.4, v0), P(a, y0 + 3.7, v0), P(a, y0 + 2.7, v1), P(b, y0 + 2.4, v1), P(a, y0 + 3.7, v1)]
        m.solid("sandstone_dark", p, [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
        for k in range(n + 1):
            v = v0 + 0.4 + (v1 - v0 - 0.8) * k / n
            u0, u1 = sorted((s * 3.3, s * 3.8))
            pbox(m, "sandstone", P, u0, u1, y0, y0 + 2.6, v - 0.25, v + 0.25)
    for s in windows:
        for k in range(n):
            v = v0 + (v1 - v0) * (k + 0.5) / n
            q = [P(s * 2.05, y0 + 1.3, v - 0.8), P(s * 2.05, y0 + 1.3, v + 0.8), P(s * 2.05, y0 + 2.9, v + 0.8), P(s * 2.05, y0 + 2.9, v - 0.8)]
            m.face("stone_shadow", q, P(0.0, y0 + 2.1, v))


def aw_porch(m, P, hw, y0, wall, rise, v0, v1):
    """One arm of a gate or pavilion, with its gable and door at v1."""
    pbox(m, "sandstone", P, -hw, hw, y0, y0 + wall, v0, v1)
    vault(m, "sandstone_dark", P, hw + 0.25, y0 + wall, rise, v0, v1)
    pgable(m, "sandstone", P, -hw - 0.5, hw + 0.5, y0 + wall - 0.3, y0 + wall + rise * 1.55, v1 - 0.1, v1 + 0.4)
    pane(m, "stone_shadow", P, -hw * 0.42, hw * 0.42, y0 + 0.05, y0 + wall * 0.72, v1 + 0.04)


def aw_pavilion(m, x, z, y0, arms, wall=5.0, rise=2.6, hw=2.8, stairs=None):
    """A cross of four arms (front, right, back, left lengths), each stepping down towards its end; stairs: down to the
    level y in front of the arms it names, as (y, (arm numbers))."""
    for k, length in enumerate(arms):
        P = placer(x, z, 90.0 * k)
        aw_porch(m, P, hw, y0, wall, rise, 0.0, length * 0.62)
        aw_porch(m, P, hw * 0.78, y0, wall * 0.78, rise * 0.8, length * 0.62, length)
        if stairs and k in stairs[1]:
            # The platform under the arm, and a flight down from it.
            pbox(m, "sandstone", P, -hw - 1.3, hw + 1.3, stairs[0], y0, 0.0, length + 1.2)
            drop = y0 - stairs[0]
            flight(m, "sandstone_dark", P, hw * 0.75, stairs[0], y0, length + 1.2, length + 1.2 + drop * 0.9, 6)


def aw_tower(m, x, z, profile, tiers):
    """A tower like a lotus bud: tiers on a many-cornered plan, each with a cornice and leaf-shaped stones on its edge."""
    y0, y1 = profile[0][0], profile[-1][0]
    top = y1 - (y1 - y0) * 0.1
    for k in range(tiers):
        # the tiers get lower as they rise
        a = y0 + (top - y0) * (1.0 - (1.0 - k / tiers) ** 1.35)
        b = y0 + (top - y0) * (1.0 - (1.0 - (k + 1) / tiers) ** 1.35)
        r, rn = lerp_table(profile, a), lerp_table(profile, b)
        ring_prism(m, "sandstone", x, z, star(x, z, r * 0.97, inner=0.9), a, b - (b - a) * 0.25)
        ring_prism(m, "sandstone_dark", x, z, star(x, z, (r * 0.45 + rn * 0.55) * 1.05, inner=0.9), b - (b - a) * 0.25, b)
        if k < tiers - 1:
            for j in range(8):
                t = math.radians(45.0 * j)
                px, pz = x + rn * 1.0 * math.sin(t), z + rn * 1.0 * math.cos(t)
                m.frustum("sandstone", px, pz, r * 0.13, 0.0, b - 0.02, b + (b - a) * 0.42, seg=4)
    r = lerp_table(profile, top)
    lathe(m, "sandstone_dark", x, z, [(top, r * 0.8), (top + (y1 - top) * 0.35, r * 0.95), (top + (y1 - top) * 0.6, r * 0.45), (y1, 0.0)], seg=8)


def aw_ring(m, box, y0, aisles, windows, gap):
    """The four runs of a gallery round the rectangle box (x0, x1, z0, z1), stopping gap metres short of its corners."""
    x0, x1, z0, z1 = box
    for deg, c, lo, hi in ((0.0, x1, z0, z1), (180.0, -x0, -z1, -z0), (90.0, -z0, x0, x1), (270.0, z1, -x1, -x0)):
        P = placer(0.0, 0.0, deg)                    # u runs outward from the rectangle, v along the side
        aw_gallery(m, lambda u, y, v, P=P, c=c: P(c + u, y, v), lo + gap, hi - gap, y0, aisles=aisles, windows=windows)


def angkor_real(m):
    x0, x1, z0, z1 = AW_L1
    # the outer level: a lawn inside the first gallery, the gallery on its moulded base
    m.box("grass", x0, x1, 0.0, 0.25, z0, z1)
    for lo, hi, y in ((-6.0, 6.6, 1.6), (-5.0, 5.6, 2.8), (-4.0, 4.6, AW_Y1)):
        m.box("sandstone", x0 - hi, x1 + hi, 0.0, y, z1 + lo, z1 + hi)
        m.box("sandstone", x0 - hi, x1 + hi, 0.0, y, z0 - hi, z0 - lo)
        m.box("sandstone", x1 + lo, x1 + hi, 0.0, y, z0 - lo, z1 + lo)
        m.box("sandstone", x0 - hi, x0 - lo, 0.0, y, z0 - lo, z1 + lo)
    aw_ring(m, AW_L1, AW_Y1, (1,), (), 0.0)
    for x, z in ((x0, z0), (x1, z0), (x0, z1), (x1, z1)):
        out = [0 if z > 0 else 2, 1 if x > 0 else 3]
        aw_pavilion(m, x, z, AW_Y1, [11.0 if k in out else 8.0 for k in range(4)], stairs=(0.0, out))
    # the gates: three in the west front, the middle one the largest, three in the east, one north and one south
    for x, wall, rise, hw, arm in ((AW_CLOISTER_X[0], 5.4, 2.8, 3.0, 10.5), (AW_CLOISTER_X[1], 7.0, 3.6, 3.8, 12.5), (AW_CLOISTER_X[2], 5.4, 2.8, 3.0, 10.5)):
        aw_pavilion(m, x, z1, AW_Y1, [arm, 9.0, 4.0, 9.0], wall, rise, hw, stairs=(0.0, (0,)))
    for x, arm in ((-24.4, 11.0), (0.4, 16.0), (23.7, 11.0)):
        aw_pavilion(m, x, z0, AW_Y1, [4.0, 8.0, arm, 8.0], 5.4, 2.8, 3.0, stairs=(0.0, (2,)))
    aw_pavilion(m, x1, 0.5, AW_Y1, [8.0, 19.0, 4.0, 8.0], 5.4, 2.8, 3.0, stairs=(0.0, (1,)))
    aw_pavilion(m, x0, 0.4, AW_Y1, [8.0, 4.0, 8.0, 13.0], 5.4, 2.8, 3.0, stairs=(0.0, (3,)))
    # the cruciform cloister between the first and the second gallery
    za, zb = AW_L2[3] + 3.0, z1 - 4.0
    for x in AW_CLOISTER_X:
        m.box("sandstone", x - 4.6, x + 4.6, 0.0, AW_Y1, za, zb)
        aw_gallery(m, placer(x, 0.0, 0.0), za - 3.0, zb + 4.0, AW_Y1, aisles=(-1, 1))
    m.box("sandstone", AW_CLOISTER_X[0], AW_CLOISTER_X[2], 0.0, AW_Y1, AW_CLOISTER_Z - 4.6, AW_CLOISTER_Z + 4.6)
    P = placer(0.0, AW_CLOISTER_Z, 90.0)
    aw_gallery(m, P, AW_CLOISTER_X[0] - 6.0, AW_CLOISTER_X[2] + 6.0, AW_Y1, aisles=(-1, 1))
    # the libraries: two large ones in the outer court, two small on the second level
    for x, z, half, y0 in ((68.9, 90.2, (16.0, 8.4), 0.25), (-66.2, 88.6, (16.0, 8.4), 0.25), (14.6, 48.4, (8.6, 5.6), AW_COURT),
                           (-14.5, 48.3, (8.6, 5.6), AW_COURT)):
        big = half[0] > 10.0
        floor = AW_Y1 if big else AW_COURT + 1.6
        for k in range(3):
            o = 1.4 - 0.7 * k
            m.box("sandstone", x - half[1] + 2.2 - o, x + half[1] - 2.2 + o, y0, y0 + (floor - y0) * (k + 1) / 3, z - half[0] + 3.0 - o, z + half[0] - 3.0 + o)
        arms = [half[0] - 1.6, half[1] - 1.2, half[0] - 1.6, half[1] - 1.2]
        aw_pavilion(m, x, z, floor, arms, 5.0 if big else 3.8, 3.0 if big else 2.4, 3.0 if big else 2.4, stairs=(y0, (0, 1, 2, 3)))
    # the second level: a solid base in three mouldings, its closed gallery with blind windows, and its pavilions
    x0, x1, z0, z1 = AW_L2
    for o, y in ((5.4, 3.6), (4.4, 7.2), (3.4, AW_COURT)):
        m.box("sandstone", x0 - o, x1 + o, 0.0, y, z0 - o, z1 + o)
    for a in ((x0 - 3.0, x1 + 3.0, z1 - 3.0, z1 + 3.0), (x0 - 3.0, x1 + 3.0, z0 - 3.0, z0 + 3.0),
              (x0 - 3.0, x0 + 3.0, z0 + 3.0, z1 - 3.0), (x1 - 3.0, x1 + 3.0, z0 + 3.0, z1 - 3.0)):
        m.box("sandstone", a[0], a[1], AW_COURT, AW_Y2, a[2], a[3])
    aw_ring(m, AW_L2, AW_Y2, (), (1,), 0.0)
    for x, z in ((x0, z0), (x1, z0), (x0, z1), (x1, z1)):
        out = [0 if z > 0 else 2, 1 if x > 0 else 3]
        aw_pavilion(m, x, z, AW_Y2, [7.6 if k in out else 6.0 for k in range(4)], stairs=(0.25, out))
        aw_tower(m, x, z, [(AW_Y2 + 6.0, 3.6), (AW_Y2 + 9.0, 3.2), (AW_Y2 + 11.5, 2.2), (AW_Y2 + 12.5, 1.6)], 3)     # their broken towers
    for x in AW_CLOISTER_X:
        aw_pavilion(m, x, z1, AW_Y2, [4.0, 6.0, 4.0, 6.0])
    aw_pavilion(m, 0.6, z0, AW_Y2, [3.0, 6.0, 13.0, 6.0], stairs=(0.25, (2,)))
    aw_pavilion(m, x1, 0.2, AW_Y2, [6.0, 11.0, 3.0, 6.0], stairs=(0.25, (1,)))
    aw_pavilion(m, x0, 0.0, AW_Y2, [6.0, 3.0, 6.0, 11.0], stairs=(0.25, (3,)))
    # the upper level: the steep stepped pyramid with its twelve stairs
    cx, cz = (AW_L3[0] + AW_L3[1]) / 2, (AW_L3[2] + AW_L3[3]) / 2
    rise = AW_Y3 - AW_COURT
    for k in range(4):
        y0, y1 = AW_COURT + rise * k / 4, AW_COURT + rise * (k + 1) / 4
        for dx, dz, hx, hz in [(0.0, 0.0, 31.6, 31.6)] + [(sx * 26.3, sz * 26.3, 10.2, 10.2) for sx in (-1, 1) for sz in (-1, 1)] + [
                (0.0, 0.0, 38.4, 7.0), (0.0, 0.0, 7.0, 40.5)]:
            o = 1.0 * k
            sq_frustum_rect(m, "sandstone", cx + dx, cz + dz, hx - o, hz - o, hx - o - 0.5, hz - o - 0.5, 0.0, y0, y1 - 0.5)
            sq_frustum_rect(m, "sandstone_dark", cx + dx, cz + dz, hx - o - 0.2, hz - o - 0.2, hx - o - 0.2, hz - o - 0.2, 0.0, y1 - 0.5, y1)
    for k in range(4):
        for off, reach in ((-26.3, 33.3), (0.0, 37.0 if k % 2 == 0 else 35.0), (26.3, 33.3)):
            P = placer(cx, cz, 90.0 * k)
            Q = lambda u, y, v, P=P, off=off: P(u + off, y, v)
            flight(m, "sandstone_dark", Q, 1.8, AW_COURT, AW_Y3, reach - 0.4, reach + 7.0, 13)
    aw_ring(m, AW_L3, AW_Y3, (-1,), (1,), 0.0)
    for k in range(4):
        aw_gallery(m, placer(cx, cz, 90.0 * k), 6.0, 25.6, AW_Y3, aisles=(-1, 1))
        aw_porch(m, placer(cx, cz, 90.0 * k), 2.9, AW_Y3, 5.2, 2.8, 22.0, 33.0 if k else 36.0)
    # the four corner towers and the central one, each on a square body with its porches
    for x, z in AW_CORNERS:
        aw_pavilion(m, x, z, AW_Y3, [8.2] * 4, 4.4, 2.4, 2.5)
        m.cbox("sandstone", x, z, 10.6, 10.6, AW_Y3, 26.6)
        aw_tower(m, x, z, AW_CORNER_PROFILE, 7)
    aw_pavilion(m, 0.0, 0.0, AW_Y3, [12.4] * 4, 9.4, 4.0, 3.4)
    m.cbox("sandstone", 0.0, 0.0, 14.8, 14.8, AW_Y3, 35.0)
    m.cbox("sandstone", 0.0, 0.0, 12.8, 12.8, 35.0, 39.6)
    aw_tower(m, 0.0, 0.0, AW_CENTRE_PROFILE, 9)
    # the cruciform terrace before the west gate, its steps on its four ends, with naga rails (as plain parapets)
    a, b, c = AW_TERRACE
    m.box("sandstone", -3.8, 4.5, 0.0, AW_Y1, a + 3.0, b - 3.0)
    m.box("sandstone", -7.6, 8.2, 0.0, AW_Y1 - 0.02, c - 3.8, c + 3.8)
    for deg, reach, x, z in ((0.0, b - 3.0, 0.35, 0.0), (180.0, -(a + 3.0), 0.35, 0.0), (90.0, 7.8, 0.35, c), (270.0, 8.0, 0.35, c)):
        flight(m, "sandstone_dark", placer(x, z, deg), 2.6, 0.0, AW_Y1, reach, reach + 3.0, 6)
    for s in (-3.6, 4.1):
        for za, zb in ((a + 3.0, c - 3.8), (c + 3.8, b - 3.0)):
            m.box("sandstone_dark", s, s + 0.3, AW_Y1, AW_Y1 + 0.7, za, zb)


def angkor_build(m):
    angkor_real(m)
    finish(m, AW_ID)


AW_LAT2, AW_LON2 = origin_at(angkor_build, AW_ID, AW_LAT, AW_LON, AW_HEADING)


@landmark(
    AW_ID, "Angkor Wat",
    "The great temple of Angkor in Cambodia, built in the 12th century: three galleries rising one above the other, a steep "
    "stepped pyramid with twelve stairways, and five towers shaped like lotus buds, the middle one 62 m high. A cross-shaped terrace "
    "stands before its western front. The temple alone: its moat and outer enclosure are not part of it.",
    "Angkor Wat",
    dict(latitude=AW_LAT2, longitude=AW_LON2, heading_deg=AW_HEADING, osm="relation/1535019"),
    storeys=3, jobs=300, basement_levels=0, depth_m=4.0)
def angkor(m):
    angkor_build(m)


# Hours, ticket (in euros) and capacity are estimates: OSM gives none for the temple.
attraction(AW_ID, "landmark", 9000, 5, 17.5, "daily", 35, 180, True)


# =============================================================================
# Borobudur
# =============================================================================

BB_ID = "borobudur"
BB_LAT, BB_LON = -7.6079399, 110.2038182     # the great stupa (OSM way 888702914)
BB_HEADING = 90.0                            # the main stairway, east; four-fold symmetric
BB_H = 34.0                                  # OSM height (none in Wikidata)
# The stepped plans, (half width, as far from the axis), and each terrace's levels (OSM relations 22176009 to 22176014).
BB_BASE = [(60.1, 24.4), (57.0, 41.7), (54.2, 54.2)]
BB_STAIR = 63.2                              # the ends of the four stairs on the foot
BB_SQUARE = [
    ([(49.1, 13.2), (45.4, 30.0), (42.0, 42.0)], 4.0, 7.0, 104),
    ([(45.0, 9.4), (41.5, 25.7), (39.1, 39.1)], 7.0, 11.0, 104),
    ([(40.9, 5.5), (37.8, 22.4), (35.1, 35.1)], 11.0, 14.0, 88),
    ([(37.4, 2.4), (34.4, 18.5), (31.3, 31.3)], 14.0, 17.0, 72),
    ([(30.5, 14.6), (27.3, 27.3)], 17.0, 20.0, 64)]
BB_ROUND = [(25.8, 20.0, 22.0), (19.9, 22.0, 24.0), (13.4, 24.0, 26.0)]      # relations 22176015 to 22176017: radius, levels
BB_STUPAS = [(24.2, 22.0, 32), (17.0, 24.0, 24), (11.5, 26.0, 16)]           # the 72 small stupas (OSM): ring, floor, number


def bb_stupa(m, x, z, y):
    """A small stupa: a round lotus base, a latticed bell with its lozenges, a square top and a spike."""
    lathe(m, "andesite", x, z, [(y, 1.65), (y + 0.5, 1.65), (y + 0.5, 1.43), (y + 1.4, 1.4), (y + 2.1, 1.12), (y + 2.55, 0.62)], seg=10)
    m.cbox("andesite", x, z, 0.75, 0.75, y + 2.55, y + 2.9)
    m.frustum("andesite", x, z, 0.26, 0.1, y + 2.9, y + 3.7, seg=6)
    for row, (ya, yb, ra, rb) in enumerate(((y + 0.75, y + 1.4, 1.46, 1.42), (y + 1.42, y + 2.05, 1.42, 1.16))):
        for k in range(10):
            a = 2.0 * math.pi * (k + (0.0 if row else 0.5) + 0.0) / 10
            c, s = math.cos(a), math.sin(a)
            rm = (ra + rb) / 2
            w = 0.2
            f = 1.0 if row else 0.975
            m.face("stone_shadow", [(x + ra * f * c, ya, z + ra * f * s), (x + rm * f * c - w * s, (ya + yb) / 2, z + rm * f * s + w * c),
                                    (x + rb * f * c, yb, z + rb * f * s), (x + rm * f * c + w * s, (ya + yb) / 2, z + rm * f * s - w * c)], (x, y + 1.0, z))


def bb_niches(m, pts, y, count):
    """The balustrade along a terrace's edge: a wall crowned by niches with small spires, count of them round it."""
    n = len(pts)
    lengths = [math.hypot(pts[(i + 1) % n][0] - pts[i][0], pts[(i + 1) % n][1] - pts[i][1]) for i in range(n)]
    pitch = math.fsum(lengths) / count
    for i in range(n):
        (ax, az), (bx, bz) = pts[i], pts[(i + 1) % n]
        length = lengths[i]
        ux, uz = (bx - ax) / length, (bz - az) / length
        nx, nz = uz, -ux
        if nx * (ax + bx) + nz * (az + bz) < 0:
            nx, nz = -nx, -nz
        deg = math.degrees(math.atan2(nx, nz))
        P = placer((ax + bx) / 2, (az + bz) / 2, deg)
        pbox(m, "andesite", P, -length / 2, length / 2, y, y + 1.1, -0.7, 0.0)
        k = int(round(length / pitch)) if length > pitch else 1
        for j in range(k):
            u = -length / 2 + length * (j + 0.5) / k
            pos = P(u, 0.0, 0.0)
            if min(abs(pos[0]), abs(pos[2])) < 1.9:
                continue                                  # the stairways pass here
            pbox(m, "andesite", P, u - 0.62, u + 0.62, y + 1.1, y + 2.1, -0.75, 0.1)
            pane(m, "stone_shadow", P, u - 0.3, u + 0.3, y + 1.15, y + 1.9, 0.13)
            q = P(u, 0.0, -0.32)
            m.frustum("andesite", q[0], q[2], 0.55, 0.0, y + 2.1, y + 3.3, seg=5)


def borobudur_real(m):
    # the broad foot, in two steps
    ring_prism(m, "andesite", 0.0, 0.0, redented(BB_BASE), 0.0, 2.4)
    ring_prism(m, "andesite", 0.0, 0.0, redented([(h - 1.6, w - 1.6) for h, w in BB_BASE]), 2.4, 4.0)
    # the five square terraces with their balustrades; the carved walls between them carry bands
    for steps, y0, y1, count in BB_SQUARE:
        pts = redented(steps)
        ring_prism(m, "andesite", 0.0, 0.0, pts, y0, y1)
        ring_prism(m, "andesite_dark", 0.0, 0.0, redented([(h + 0.25, w + 0.25) for h, w in steps]), y0, y0 + 0.5)
        ring_prism(m, "andesite_dark", 0.0, 0.0, redented([(h + 0.2, w + 0.2) for h, w in steps]), y1 - 0.4, y1 + 0.02)
        bb_niches(m, pts, y1, count)
    # the four stairways straight up the middles, with a gateway at each terrace
    for k in range(4):
        P = placer(0.0, 0.0, 90.0 * k)
        flight(m, "andesite_dark", P, 2.2, 0.0, 4.0, 57.9, BB_STAIR, 7)
        for steps, y0, y1, _ in BB_SQUARE:
            h = steps[0][0]
            flight(m, "andesite_dark", P, 1.6, y0, y1, h - 0.4, h + (y1 - y0) * 0.95, 7)
            pbox(m, "andesite", P, -2.6, -1.3, y1, y1 + 3.2, h - 2.4, h - 0.6)
            pbox(m, "andesite", P, 1.3, 2.6, y1, y1 + 3.2, h - 2.4, h - 0.6)
            pbox(m, "andesite", P, -2.6, 2.6, y1 + 3.2, y1 + 4.2, h - 2.4, h - 0.6)
            q = P(0.0, 0.0, h - 1.5)
            m.frustum("andesite", q[0], q[2], 1.5, 0.0, y1 + 4.2, y1 + 6.4, seg=6)
        for r, y0, y1 in BB_ROUND:
            flight(m, "andesite_dark", P, 1.5, y0, y1, r - 1.0, r + 1.7, 5)
    # the three round terraces and their 72 latticed stupas
    for r, y0, y1 in BB_ROUND:
        m.frustum("andesite", 0.0, 0.0, r, r, y0, y1 - 0.35, seg=40)
        m.frustum("andesite_dark", 0.0, 0.0, r + 0.2, r + 0.2, y1 - 0.35, y1, seg=40)
    for r, y, n in BB_STUPAS:
        for k in range(n):
            a = 2.0 * math.pi * (k + 0.5) / n
            bb_stupa(m, r * math.sin(a), r * math.cos(a), y)
    # the great stupa: 17.9 m across at its foot, 10 m at the bell's crown (OSM), its square top and spire to 34 m
    y = BB_ROUND[-1][2]
    lathe(m, "andesite", 0.0, 0.0, [(y, 8.9), (y + 0.4, 8.9), (y + 0.4, 7.7), (y + 0.8, 7.7), (y + 0.8, 6.6), (y + 1.2, 6.6), (y + 1.2, 5.7),
                                    (y + 3.0, 5.65), (y + 4.2, 5.2), (y + 5.1, 4.3), (y + 5.7, 3.1), (y + 6.0, 1.9)], seg=28)
    lathe(m, "andesite_dark", 0.0, 0.0, [(y + 1.5, 5.9), (y + 1.95, 5.9)], seg=28)
    m.cbox("andesite", 0.0, 0.0, 2.4, 2.4, y + 5.7, y + 6.5)
    m.frustum("andesite", 0.0, 0.0, 0.85, 0.5, y + 6.5, BB_H, seg=8)


def borobudur_build(m):
    borobudur_real(m)
    finish(m, BB_ID)


BB_LAT2, BB_LON2 = origin_at(borobudur_build, BB_ID, BB_LAT, BB_LON, BB_HEADING)


@landmark(
    BB_ID, "Borobudur",
    "The great Buddhist monument of central Java, from about 800: a stone hill of five square terraces with balustrades of niches, "
    "three round terraces with 72 small latticed stupas and the great stupa at the top, 34 m high, with a stairway up the "
    "middle of each side.",
    "Borobudur",
    dict(latitude=BB_LAT2, longitude=BB_LON2, heading_deg=BB_HEADING, osm="relation/22176009"),
    storeys=1, jobs=200, basement_levels=0, depth_m=4.0)
def borobudur(m):
    borobudur_build(m)


# Hours, ticket (in euros) and capacity are estimates: OSM gives none.
attraction(BB_ID, "landmark", 8000, 6.5, 16.5, "tue-sun", 25, 150, True)


# =============================================================================
# Notre-Dame Cathedral Basilica of Saigon
# =============================================================================

SG_ID = "saigon-notre-dame-basilica"
SG_HEADING = 134.0                           # the front faces south-east (the outline's axis, OSM way 801950766)
SG_LAT, SG_LON = at_place(10.779722, 106.699167, SG_HEADING, 7.3, 0.0)    # Wikidata's point, moved onto the outline's axis
SG_FRONT, SG_BACK = 28.8, -60.1              # the outline's ends along the axis: 88.9 m
SG_H = 60.5                                  # the crosses on the spires (published; none in Wikidata or OSM)
SG_SPIRE, SG_TOWER = 57.6, 36.6              # the iron spires' tips and the brick towers' tops (published)
SG_NAVE, SG_RIDGE = 20.0, 26.5               # the nave's walls and ridge (estimates)
SG_AISLE = 10.5


def sg_spire(m, x, z):
    """A brick tower with corner buttresses, three storeys of arched openings and its eight-sided iron spire."""
    h = 4.25
    m.cbox("stone_cream", x, z, 2 * h + 0.6, 2 * h + 0.6, 0.0, 1.6)
    m.cbox("brick_red", x, z, 2 * h, 2 * h, 1.6, SG_TOWER)
    for sx in (-1, 1):
        for sz in (-1, 1):
            m.cbox("brick_red", x + sx * (h - 0.5), z + sz * (h - 0.5), 1.5, 1.5, 1.6, SG_TOWER - 2.0)
            m.cbox("stone_cream", x + sx * (h - 0.5), z + sz * (h - 0.5), 1.6, 1.6, SG_TOWER - 2.0, SG_TOWER + 0.6)
            m.frustum("stone_cream", x + sx * (h - 0.5), z + sz * (h - 0.5), 0.9, 0.0, SG_TOWER + 0.6, SG_TOWER + 4.2, seg=4)
    for y in (13.2, 21.4, 29.0, SG_TOWER - 0.8):
        m.cbox("stone_cream", x, z, 2 * h + 0.5, 2 * h + 0.5, y, y + 0.7)
    for k in range(4):
        P = placer(x, z, 90.0 * k)
        for y0, y1, us, hw in ((15.0, 20.4, (-1.35, 1.35), 0.8), (23.0, 28.2, (-1.35, 1.35), 0.8), (30.4, 35.2, (-2.0, 0.0, 2.0), 0.72)):
            for u in us:
                arch_pane(m, "stone_cream", P, u, y0 - 0.25, y1 + 0.3, hw + 0.28, h + 0.04)
                arch_pane(m, "window", P, u, y0, y1, hw, h + 0.08)
    lathe(m, "zinc", x, z, [(SG_TOWER, 4.3), (SG_TOWER + 1.6, 3.5), (SG_TOWER + 8.0, 2.35), (SG_SPIRE, 0.12)], seg=8)
    for k in range(4):                                                        # the spire's small dormers
        P = placer(x, z, 90.0 * k)
        pbox(m, "zinc", P, -0.7, 0.7, SG_TOWER + 1.2, SG_TOWER + 3.4, 2.0, 3.7)
        pgable(m, "zinc", P, -0.9, 0.9, SG_TOWER + 3.4, SG_TOWER + 5.0, 1.8, 3.8)
        pane(m, "window", P, -0.4, 0.4, SG_TOWER + 1.6, SG_TOWER + 3.2, 3.74)
    m.cbox("steel", x, z, 0.24, 0.24, SG_SPIRE - 0.6, SG_H)
    m.cbox("steel", x, z, 1.7, 0.24, SG_H - 1.25, SG_H - 0.98)


def saigon_real(m):
    zt = 24.5
    zf = zt + 3.6                                                             # the face between the towers
    # the plinth under the whole plan
    m.box("stone_cream", -13.5, 13.5, 0.0, 1.0, -26.0, SG_FRONT - 0.7)
    m.box("stone_cream", -17.3, 17.3, 0.0, 1.0, -26.8, -13.6)
    m.box("stone_cream", -11.6, 11.6, 0.0, 1.0, -46.0, -26.0)
    m.frustum("stone_cream", 0.0, -46.0, 11.8, 11.8, 0.0, 1.0, seg=20)
    # the nave and choir, high; the aisles and their chapels, low, with lean-to roofs
    m.box("brick_red", -6.6, 6.6, 1.0, SG_NAVE, -46.0, zf - 0.6)
    m.gable_roof("terracotta", -7.1, 7.1, -46.0, zf - 0.6, SG_NAVE, SG_RIDGE - SG_NAVE, along="z")
    m.box("brick_red", -13.2, 13.2, 1.0, SG_AISLE, -26.0, 22.0)
    m.box("brick_red", -11.4, 11.4, 1.0, SG_AISLE, -46.0, -26.0)
    for s in (-1, 1):
        for hw, za, zb in ((13.6, -13.6, 21.0), (11.8, -46.0, -26.6)):
            a, b = s * 6.6, s * hw
            p = [(a, SG_AISLE, za), (b, SG_AISLE, za), (a, SG_AISLE + 4.0, za), (a, SG_AISLE, zb), (b, SG_AISLE, zb), (a, SG_AISLE + 4.0, zb)]
            m.solid("terracotta", p, [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
    # the bays: buttresses, aisle windows and the clerestory's pairs
    for s, deg in ((1, 90.0), (-1, 270.0)):
        P = placer(0.0, 0.0, deg)
        side = lambda z, s=s: -z if s == 1 else z                              # along the wall as the placer runs
        for k in range(7):
            z = -11.0 + 5.0 * k
            pane(m, "stone_cream", P, side(z) - 2.5, side(z) + 2.5, SG_AISLE - 0.7, SG_AISLE - 0.1, 13.24)
            arch_pane(m, "stone_cream", P, side(z), 3.2, 8.9, 1.25, 13.24)
            arch_pane(m, "window", P, side(z), 3.5, 8.6, 0.95, 13.28)
            for d in (-0.95, 0.95):
                arch_pane(m, "stone_cream", P, side(z) + d, 15.1, 18.8, 0.78, 6.64)
                arch_pane(m, "window", P, side(z) + d, 15.3, 18.6, 0.56, 6.68)
            zb = z - 2.5
            pbox(m, "brick_red", P, side(zb) - 0.45, side(zb) + 0.45, 1.0, SG_AISLE + 0.4, 13.0, 14.0)
            pbox(m, "stone_cream", P, side(zb) - 0.55, side(zb) + 0.55, SG_AISLE + 0.4, SG_AISLE + 1.0, 12.8, 14.1)
            pbox(m, "brick_red", P, side(zb) - 0.35, side(zb) + 0.35, SG_AISLE + 2.0, SG_NAVE - 0.4, 6.4, 7.3)
        pane(m, "stone_cream", P, -21.0, 46.0, SG_NAVE - 0.6, SG_NAVE - 0.05, 6.66) if s == 1 else pane(m, "stone_cream", P, -46.0, 21.0, SG_NAVE - 0.6, SG_NAVE - 0.05, 6.66)
        for z in (-31.0, -36.0, -41.0):
            arch_pane(m, "stone_cream", P, side(z), 3.2, 8.9, 1.25, 11.44)
            arch_pane(m, "window", P, side(z), 3.5, 8.6, 0.95, 11.48)
            arch_pane(m, "stone_cream", P, side(z), 15.1, 18.8, 0.9, 6.64)
            arch_pane(m, "window", P, side(z), 15.3, 18.6, 0.68, 6.68)
    # the transept, a cross of the nave's height, its gables with a rose each
    zc = -20.2
    m.box("brick_red", -16.6, 16.6, 1.0, SG_NAVE, zc - 6.0, zc + 6.0)
    m.gable_roof("terracotta", -16.6, 16.6, zc - 6.5, zc + 6.5, SG_NAVE, SG_RIDGE - SG_NAVE, along="x")
    for deg in (90.0, 270.0):
        P = placer(0.0, zc, deg)
        pgable(m, "brick_red", P, -6.7, 6.7, SG_NAVE - 0.1, SG_RIDGE + 0.8, 16.2, 17.0)
        pbox(m, "stone_cream", P, -6.3, 6.3, SG_NAVE - 0.7, SG_NAVE - 0.1, 16.5, 17.05)
        for u in (-6.0, 6.0):
            pbox(m, "brick_red", P, u - 0.6, u + 0.6, 1.0, SG_NAVE + 2.2, 16.0, 17.4)
            pbox(m, "stone_cream", P, u - 0.7, u + 0.7, SG_NAVE + 2.2, SG_NAVE + 2.8, 15.9, 17.5)
        sg_rose(m, P, 0.0, 15.2, 2.3, 16.64)
        for u in (-3.0, 0.0, 3.0):
            arch_pane(m, "stone_cream", P, u, 4.0, 11.0, 1.1, 16.64)
            arch_pane(m, "window", P, u, 4.3, 10.7, 0.8, 16.68)
    # the apse: the choir's round end, the ambulatory round it and five chapels
    m.frustum("brick_red", 0.0, -46.0, 6.6, 6.6, 1.0, SG_NAVE, seg=20)
    m.frustum("terracotta", 0.0, -46.0, 7.1, 0.0, SG_NAVE, SG_RIDGE, seg=20)
    m.frustum("brick_red", 0.0, -46.0, 11.4, 11.4, 1.0, SG_AISLE - 1.0, seg=20)
    m.frustum("terracotta", 0.0, -46.0, 11.8, 6.4, SG_AISLE - 1.0, SG_AISLE + 3.0, seg=20)
    for k in range(5):
        a = 180.0 + 38.0 * (k - 2)
        P = placer(0.0, -46.0, a)
        q = P(0.0, 0.0, 11.2)
        m.frustum("stone_cream", q[0], q[2], 3.1, 3.1, 0.0, 1.0, seg=12)
        m.frustum("brick_red", q[0], q[2], 2.8, 2.8, 1.0, 8.0, seg=12)
        m.frustum("terracotta", q[0], q[2], 3.1, 0.0, 8.0, 11.0, seg=12)
        for d in (-35.0, 0.0, 35.0):
            arch_pane(m, "window", placer(q[0], q[2], a + d), 0.0, 3.0, 6.8, 0.55, 2.78)
        arch_pane(m, "window", P, 0.0, 15.0, 18.4, 0.8, 6.62)
    # the front: two towers, and between them the porch, the gallery and the gable with its rose
    for s in (-1, 1):
        sg_spire(m, s * 9.35, zt)
    P = placer(0.0, 0.0, 0.0)
    m.box("brick_red", -5.2, 5.2, 1.0, 21.4, 18.0, zf)
    m.box("stone_cream", -5.2, 5.2, 21.4, 22.1, 18.0, zf + 0.2)
    pgable(m, "brick_red", P, -5.2, 5.2, 22.1, 27.6, zf - 1.2, zf)
    m.cbox("stone_cream", 0.0, zf - 0.6, 0.35, 0.35, 27.3, 30.0)
    m.cbox("stone_cream", 0.0, zf - 0.6, 1.5, 0.35, 28.6, 29.0)
    for y in (10.0, 13.2):
        m.box("stone_cream", -5.2, 5.2, y, y + 0.6, zf - 0.5, zf + 0.2)
    sg_rose(m, P, 0.0, 17.6, 2.5, zf + 0.04)
    for u in (-3.6, -1.8, 0.0, 1.8, 3.6):
        arch_pane(m, "window", P, u, 10.9, 12.9, 0.6, zf + 0.04)
    for u, hw, top in ((0.0, 1.9, 9.0), (-9.35, 1.35, 7.6), (9.35, 1.35, 7.6)):
        v = zf if u == 0.0 else zt + 4.25
        pbox(m, "brick_red", P, u - hw - 1.0, u + hw + 1.0, 0.0, top + 0.6, v, v + 0.55)
        pgable(m, "stone_cream", P, u - hw - 1.1, u + hw + 1.1, top + 0.6, top + 2.6, v, v + 0.6)
        arch_pane(m, "stone_cream", P, u, 0.9, top, hw + 0.3, v + 0.59)
        arch_pane(m, "door", P, u, 0.9, top - 0.4, hw - 0.1, v + 0.63)
        flight(m, "stone_cream", lambda a, y, b, u=u: (u + a, y, b), hw + 0.9, 0.0, 0.9, v + 0.55, v + 1.9, 4) if u == 0.0 else None
    m.box("stone_cream", -13.5, 13.5, 0.0, 0.5, zt + 4.0, SG_FRONT + 0.2)


def sg_rose(m, P, u, y, r, v):
    """A round window facing out of a wall: a stone ring, dark glass and eight spokes."""
    disc = lambda rr, vv: [P(u + rr * math.sin(2 * math.pi * k / 16), y + rr * math.cos(2 * math.pi * k / 16), vv) for k in range(16)]
    back = P(u, y, v - 1.0)
    m.face("stone_cream", disc(r, v), back)
    m.face("window", disc(r * 0.82, v + 0.04), back)
    for k in range(4):
        a = math.pi * k / 4
        c, s = math.cos(a), math.sin(a)
        L, w = r * 0.82, r * 0.05
        m.face("stone_cream", [P(u + L * c - w * s, y + L * s + w * c, v + 0.08), P(u - L * c - w * s, y - L * s + w * c, v + 0.08),
                               P(u - L * c + w * s, y - L * s - w * c, v + 0.08), P(u + L * c + w * s, y + L * s - w * c, v + 0.08)], back)


def saigon_build(m):
    saigon_real(m)
    finish(m, SG_ID)


SG_LAT2, SG_LON2 = origin_at(saigon_build, SG_ID, SG_LAT, SG_LON, SG_HEADING)


@landmark(
    SG_ID, "Saigon Notre-Dame Basilica",
    "The red-brick cathedral of Ho Chi Minh City, finished in 1880: a long nave with a transept and a ring of chapels round its apse, "
    "and two square bell towers whose iron spires, added in 1895, carry their crosses 60.5 m up.",
    "Notre-Dame Cathedral Basilica of Saigon",
    dict(latitude=SG_LAT2, longitude=SG_LON2, heading_deg=SG_HEADING, osm="way/801950766"),
    storeys=1, jobs=15, basement_levels=0, depth_m=4.0)
def saigon(m):
    saigon_build(m)


# Hours and capacity are estimates; free.
attraction(SG_ID, "landmark", 2000, 8, 17, "daily", 0, 30, False)


# =============================================================================
# Ananda Temple, Bagan
# =============================================================================

AN_ID = "ananda-temple"
AN_LAT, AN_LON = 21.1708382, 94.8676956      # the middle of the outline (OSM way 243007907)
AN_HEADING = 76.6                            # one of its four like fronts, the eastern
AN_H = 46.0                                  # OSM height (none in Wikidata)
AN_STUPAS = [(24.8, 24.9, 10.0, 15.0, 1.5), (17.85, 17.4, 15.0, 20.0, 1.5), (10.7, 10.65, 20.0, 27.0, 1.5)]   # OSM: x, z, foot, top, half


def an_merlons(m, h, y, n, mat="whitewash", hz=None):
    """A parapet with pointed merlons round a square terrace of half width h."""
    for k in range(4):
        P = placer(0.0, 0.0, 90.0 * k)
        pbox(m, mat, P, -h, h, y, y + 0.55, h - 0.5, h)
        for j in range(n):
            u = -h + 2 * h * (j + 0.5) / n
            pgable(m, mat, P, u - h * 0.72 / n, u + h * 0.72 / n, y + 0.55, y + 1.35, h - 0.45, h - 0.05)


def an_window(m, P, u, y, v, s=1.0):
    """A window with its pointed, flame-shaped hood."""
    pbox(m, "whitewash", P, u - 1.0 * s, u + 1.0 * s, y - 0.3, y + 2.2 * s, v, v + 0.22)
    pgable(m, "whitewash", P, u - 1.25 * s, u + 1.25 * s, y + 2.2 * s, y + 4.0 * s, v, v + 0.26)
    arch_pane(m, "stone_shadow", P, u, y, y + 1.95 * s, 0.55 * s, v + 0.26, pointed=True)


def an_stupa(m, x, z, y0, y1, half, gilt):
    mat = "gold" if gilt else "whitewash"
    h = y1 - y0
    m.cbox(mat, x, z, 2 * half, 2 * half, y0, y0 + h * 0.18)
    lathe(m, mat, x, z, [(y0 + h * 0.18, half * 0.9), (y0 + h * 0.3, half * 0.85), (y0 + h * 0.48, half * 0.6), (y0 + h * 0.58, half * 0.3)], seg=8)
    m.frustum("gold", x, z, half * 0.34, 0.0, y0 + h * 0.58, y1, seg=8)


def ananda_real(m):
    # the main block and the four halls that make the Greek cross (OSM: 54.7 m square to 10 m, halls 24.4 m wide to 9 m)
    m.box("stone_cream", -27.9, 27.9, 0.0, 0.9, -27.9, 27.9)
    m.box("whitewash", -27.35, 27.35, 0.9, 10.0, -27.35, 27.35)
    m.box("concrete_light", -27.75, 27.75, 9.2, 9.8, -27.75, 27.75)
    an_merlons(m, 27.35, 10.0, 22)
    for k in range(4):
        P = placer(0.0, 0.0, 90.0 * k)
        pbox(m, "stone_cream", P, -12.7, 12.7, 0.0, 0.9, 27.0, 42.2)
        pbox(m, "whitewash", P, -12.2, 12.2, 0.9, 7.6, 27.0, 41.6)
        pbox(m, "concrete_light", P, -12.5, 12.5, 6.9, 7.4, 27.0, 41.9)
        for u0, u1 in ((-12.2, -5.75), (5.75, 12.2)):
            pbox(m, "whitewash", P, u0, u1, 7.6, 9.0, 27.0, 39.6)
            for j in range(3):
                u = u0 + (u1 - u0) * (j + 0.5) / 3
                pgable(m, "whitewash", P, u - 0.9, u + 0.9, 7.6, 8.8, 41.15, 41.55)
        # the hall's nave under its ridge, to 13 m, and the gate at its end with its flame-shaped gables
        pbox(m, "whitewash", P, -5.75, 5.75, 0.0, 10.0, 20.0, 43.0)
        p = [P(-6.0, 10.0, 18.0), P(6.0, 10.0, 18.0), P(0.0, 13.0, 18.0), P(-6.0, 10.0, 43.0), P(6.0, 10.0, 43.0), P(0.0, 13.0, 43.0)]
        m.solid("concrete_light", p, [(0, 1, 2), (3, 4, 5), (0, 1, 4, 3), (1, 2, 5, 4), (2, 0, 3, 5)])
        pgable(m, "whitewash", P, -6.0, 6.0, 9.2, 14.8, 42.6, 43.3)
        pgable(m, "gold", P, -3.6, 3.6, 7.6, 12.6, 43.3, 43.55)
        pbox(m, "whitewash", P, -3.4, 3.4, 0.0, 7.6, 43.0, 43.5)
        arch_pane(m, "stone_shadow", P, 0.0, 0.0, 6.6, 1.7, 43.54, pointed=True)
        for u in (-5.9, 5.9):
            q = P(u, 0.0, 42.6)
            m.frustum("whitewash", q[0], q[2], 0.7, 0.0, 10.0, 14.2, seg=6)
        # windows in two rows on the block's faces, one row on the halls
        for u in (-24.6, -20.4, -16.2, 16.2, 20.4, 24.6):
            an_window(m, P, u, 1.9, 27.35, 0.85)
            an_window(m, P, u, 6.0, 27.35, 0.7)
        for u in (-9.0, 9.0):
            an_window(m, P, u, 2.0, 41.6, 1.0)
        for s in (-1, 1):
            H = placer(*[P(0.0, 0.0, 34.4)[i] for i in (0, 2)], 90.0 * k + 90.0 * s)
            for u in (-4.2, 0.0, 4.2):
                an_window(m, H, u, 2.0, 12.2, 0.95)
    # the roofs and terraces stepping in to the tower (OSM: 40.6 m to 15 m, 26.4 m to 20 m, 18.4 m to 23 m, 14.8 m to 25 m, ...)
    sq_frustum(m, "concrete_light", 0.0, 0.0, 25.4, 21.4, 10.0, 12.6)
    m.box("whitewash", -20.3, 20.3, 10.0, 15.0, -20.0, 20.0)
    an_merlons(m, 20.0, 15.0, 17)
    sq_frustum(m, "concrete_light", 0.0, 0.0, 18.6, 14.4, 15.0, 17.6)
    m.box("whitewash", -13.2, 13.2, 15.0, 20.0, -13.2, 13.2)
    an_merlons(m, 13.2, 20.0, 12)
    for h, y0, y1 in ((9.2, 20.0, 23.0), (7.9, 23.0, 25.0)):
        m.box("whitewash", -h, h, y0, y1, -h, h)
        m.box("gold", -h - 0.2, h + 0.2, y1 - 0.45, y1 - 0.05, -h - 0.2, h + 0.2)
    for k in range(4):                                                         # the image houses on the tower's four faces
        P = placer(0.0, 0.0, 90.0 * k)
        for u in (-9.0, 9.0):
            an_window(m, P, u, 11.2, 20.0, 0.8)
            an_window(m, P, u * 0.62, 16.2, 13.2, 0.8)
        pbox(m, "whitewash", P, -2.6, 2.6, 13.0, 18.0, 13.0, 16.5)
        pgable(m, "whitewash", P, -3.0, 3.0, 18.0, 22.0, 13.0, 16.7)
        arch_pane(m, "stone_shadow", P, 0.0, 14.0, 17.8, 1.2, 16.74, pointed=True)
        pbox(m, "gold", P, -1.8, 1.8, 25.0, 28.0, 4.0, 7.3)
        pgable(m, "gold", P, -2.1, 2.1, 28.0, 31.0, 4.0, 7.4)
        arch_pane(m, "stone_shadow", P, 0.0, 25.2, 28.4, 0.9, 7.44, pointed=True)
    for x, z, y0, y1, half in AN_STUPAS:
        for sx in (-1, 1):
            for sz in (-1, 1):
                an_stupa(m, sx * x, sz * z, y0, y1, half, y1 > 25.0)
    # the gilded tower: a square corn cob of ribbed tiers curving in, then the bell, the rings and the umbrella
    prof = [(25.0, 6.4), (28.0, 6.15), (31.0, 5.6), (34.0, 4.7), (37.0, 3.4), (39.0, 2.2)]
    n = 12
    for k in range(n):
        a, b = 25.0 + 14.0 * k / n, 25.0 + 14.0 * (k + 1) / n
        ha, hb = lerp_table(prof, a), lerp_table(prof, b)
        sq_frustum(m, "gold", 0.0, 0.0, ha, hb + 0.12, a, b - 0.3)
        sq_frustum(m, "gold_dark", 0.0, 0.0, hb - 0.1, hb - 0.1, b - 0.3, b)
        for kk in range(4):                                                    # the raised rib up the middle of each face
            P = placer(0.0, 0.0, 90.0 * kk)
            w = ha * 0.3
            p = [P(-w, a, ha - 0.3), P(w, a, ha - 0.3), P(w, a, ha + 0.3), P(-w, a, ha + 0.3)]
            w = hb * 0.3
            p += [P(-w, b - 0.12, hb - 0.3), P(w, b - 0.12, hb - 0.3), P(w, b - 0.12, hb + 0.3), P(-w, b - 0.12, hb + 0.3)]
            m.solid("gold", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
    lathe(m, "gold", 0.0, 0.0, [(39.0, 2.2), (39.4, 2.2), (40.4, 1.6), (41.2, 0.9), (43.4, 0.35)], seg=12)
    lathe(m, "gold", 0.0, 0.0, [(43.2, 0.8), (43.6, 0.7), (43.6, 0.5), (44.2, 0.4)], seg=8)
    m.frustum("gold", 0.0, 0.0, 0.16, 0.0, 44.2, AN_H, seg=6)


def ananda_build(m):
    ananda_real(m)
    finish(m, AN_ID)


AN_LAT2, AN_LON2 = origin_at(ananda_build, AN_ID, AN_LAT, AN_LON, AN_HEADING)


@landmark(
    AN_ID, "Ananda Temple",
    "One of the great temples of Bagan in Myanmar, from the years about 1100: a white Greek cross with a gabled hall on each of its four "
    "sides, terraces stepping up over it with small stupas at their corners, and a gilded tower shaped like a corn cob, 46 m high.",
    "Ananda Temple",
    dict(latitude=AN_LAT2, longitude=AN_LON2, heading_deg=AN_HEADING, osm="way/243007907"),
    storeys=1, jobs=30, basement_levels=0, depth_m=4.0)
def ananda(m):
    ananda_build(m)


# Hours, ticket (in euros) and capacity are estimates: OSM gives none.
attraction(AN_ID, "landmark", 3000, 6, 20, "daily", 8, 45, True)


# =============================================================================
# San Agustin Church, Manila
# =============================================================================

SA_ID = "san-agustin-church-manila"
SA_LAT, SA_LON = 14.58886, 120.97535         # the point the plan below is measured about (Wikidata)
SA_HEADING = 318.7                           # the front faces north-west (the outline's axis, OSM way 89571506)
SA_H = 28.0                                  # OSM height: the tower's dome


def san_agustin_real(m):
    # the nave (OSM part 829542234: to 20 m) under its hipped roof
    m.box("render_stone", -11.5, 18.8, 0.0, 14.0, -2.0, 31.3)
    m.gable_roof("roof_tile", -12.0, 19.3, -2.0, 31.6, 14.0, 6.0, along="z", hip=9.0)
    # the crossing and its side chapels (829542235, 1120479748, 1120479749): barrel roofs, with three small cupolas
    m.box("render_stone", -11.5, 19.3, 0.0, 12.5, -19.6, -1.9)
    vault(m, "roof_tile", lambda u, y, v: (4.3 + u, y, v), 8.6, 14.0, 5.0, -19.6, -1.9, seg=8)
    m.box("render_stone", -4.2, 12.9, 12.5, 14.0, -19.6, -1.9)
    vault(m, "roof_tile", lambda u, y, v: (-7.85 + u, y, v), 3.65, 12.5, 2.5, -19.6, -1.9)
    vault(m, "roof_tile", lambda u, y, v: (16.1 + u, y, v), 3.2, 12.5, 2.5, -19.6, -1.9)
    for x, z, r, y0, y1 in ((-2.6, -10.5, 1.3, 16.0, 19.0), (4.1, -10.3, 1.0, 18.8, 21.0), (11.1, -9.5, 1.35, 16.0, 19.0)):
        m.frustum("render_stone", x, z, r, r, y0, y1 - r * 0.9, seg=8)
        lathe(m, "render_stone", x, z, [(y1 - r * 0.9, r * 1.1), (y1 - r * 0.5, r * 0.85), (y1 - 0.1, r * 0.35), (y1, 0.0)], seg=8)
    # the chancel, its gabled roof to 21 m (829542240), and the low rooms behind and beside it
    m.box("render_stone", -3.1, 11.2, 0.0, 16.0, -27.3, -19.4)
    m.gable_roof("roof_tile", -3.6, 11.7, -27.7, -18.0, 16.0, 5.0, along="z", hip=2.0)
    m.box("render_stone", -11.5, 19.3, 0.0, 9.0, -28.7, -19.5)
    m.gable_roof("roof_tile", -11.9, 19.7, -29.1, -26.0, 9.0, 3.0, along="x", hip=1.0)
    for x0, x1 in ((-9.5, -4.1), (13.0, 17.7)):
        m.box("render_stone", x0, x1, 9.0, 10.5, -27.0, -19.4)
        m.pyramid_roof("roof_tile", x0 - 0.3, x1 + 0.3, -27.3, -19.1, 10.5, 2.5)
    # buttresses and windows down both sides
    for s, x in ((1, 18.8), (-1, -11.5)):
        Q = placer(0.0, 0.0, 90.0 * s)
        v = abs(x)
        for k in range(6):
            z = 1.0 + 5.6 * k
            u = -z * s
            pbox(m, "stone_cream", Q, u - 0.7, u + 0.7, 0.0, 11.5, v - 0.2, v + 0.9)
            if k < 5:
                uu = -(z + 2.8) * s
                arch_pane(m, "stone_cream", Q, uu, 8.2, 12.2, 1.1, v + 0.03)
                arch_pane(m, "window", Q, uu, 8.5, 11.9, 0.8, v + 0.06)
    # the front (1118218045): two storeys of paired columns between cornices, a pediment with a round window over them
    x0, x1, zf = -3.4, 11.1, 39.4
    xm = (x0 + x1) / 2
    m.box("render_stone", x0, x1, 0.0, 14.0, 31.2, zf)
    m.gable_roof("roof_tile", x0, x1, 31.2, zf - 0.8, 14.0, 3.7, along="z")
    F = lambda u, y, v: (xm + u, y, zf + v)
    pgable(m, "render_stone", F, -7.35, 7.35, 14.0, 18.0, -0.9, 0.1)
    pbox(m, "stone_cream", F, -7.6, 7.6, 0.0, 1.4, -0.3, 0.75)
    for y in (6.9, 13.4):
        pbox(m, "stone_cream", F, -7.6, 7.6, y, y + 0.7, -0.2, 0.8)
        pbox(m, "stone_cream", F, -7.4, 7.4, y - 0.5, y, -0.2, 0.5)
    for y0, y1 in ((1.4, 6.4), (7.6, 12.9)):
        for u in (-6.7, -5.4, -2.9, -1.95, 1.95, 2.9, 5.4, 6.7):
            q = F(u, 0.0, 0.3)
            m.frustum("stone_cream", q[0], q[2], 0.34, 0.29, y0 + 0.3, y1 - 0.35, seg=8)
            m.cbox("stone_cream", q[0], q[2], 0.85, 0.75, y0, y0 + 0.3)
            m.cbox("stone_cream", q[0], q[2], 0.85, 0.75, y1 - 0.35, y1)
    arch_pane(m, "stone_cream", F, 0.0, 1.4, 6.2, 1.55, 0.06)
    arch_pane(m, "door", F, 0.0, 0.2, 5.9, 1.3, 0.8 - 0.7 + 0.02)
    pbox(m, "door", F, -1.3, 1.3, 0.2, 1.4, 0.7, 0.78)
    for u in (-4.15, 4.15):
        for y in (3.0, 9.0):
            pane(m, "stone_cream", F, u - 0.75, u + 0.75, y - 0.2, y + 2.6, 0.04)
            pane(m, "window", F, u - 0.5, u + 0.5, y, y + 2.3, 0.08)
    arch_pane(m, "stone_cream", F, 0.0, 8.4, 12.2, 1.25, 0.04)
    arch_pane(m, "window", F, 0.0, 8.7, 11.9, 0.95, 0.08)
    sg_rose(m, F, 0.0, 15.6, 1.15, 0.14)
    for u, y in ((-7.2, 14.1), (7.2, 14.1), (0.0, 17.8)):
        q = F(u, 0.0, -0.4)
        m.cbox("stone_cream", q[0], q[2], 0.7, 0.7, y - 0.3, y + 0.5)
        m.ellipsoid("stone_cream", q[0], y + 0.9, q[2], 0.35, 0.45, 0.35, seg=6, rings=4)
    # the one tower left, on the front's left: a square base to 14 m, two stages with cut corners to 26 m, the dome to 28 m
    cx, cz = -7.45, 34.9
    m.box("render_stone", -11.5, x0, 0.0, 14.0, 30.9, 38.85)
    m.box("stone_cream", -11.75, x0, 13.3, 14.0, 30.7, 39.1)
    m.box("stone_cream", -11.7, x0, 0.0, 1.2, 30.8, 39.1)
    m.box("stone_cream", -11.7, x0, 6.9, 7.5, 30.8, 39.1)
    cut = lambda r: [(cx + a, cz + b) for a, b in ((-r, -r * 0.72), (-r * 0.72, -r), (r * 0.72, -r), (r, -r * 0.72), (r, r * 0.72), (r * 0.72, r), (-r * 0.72, r), (-r, r * 0.72))]
    for r, y0, y1 in ((3.75, 14.0, 20.0), (3.45, 20.0, 25.6)):
        ring_prism(m, "render_stone", cx, cz, cut(r), y0, y1)
        ring_prism(m, "stone_cream", cx, cz, cut(r + 0.25), y1 - 0.5, y1)
        for k in range(4):
            T = placer(cx, cz, 90.0 * k)
            arch_pane(m, "stone_cream", T, 0.0, y0 + 0.9, y1 - 0.8, 1.25, r + 0.03)
            arch_pane(m, "window", T, 0.0, y0 + 1.1, y1 - 1.1, 0.95, r + 0.06)
    lathe(m, "render_stone", cx, cz, [(25.6, 3.2), (26.0, 3.1), (26.7, 2.75), (27.3, 1.9), (27.65, 0.6)], seg=12)
    m.frustum("stone_cream", cx, cz, 0.3, 0.0, 27.5, SA_H, seg=6)
    for y, us in ((2.6, (0.0,)), (8.6, (0.0,))):
        for u in us:
            pane(m, "window", lambda a, b, c: (cx + a, b, c), u - 0.6, u + 0.6, y, y + 2.4, 38.89)
    # the stump of the other tower, lost to an earthquake (the outline's south-west corner)
    m.box("render_stone", x1, 18.0, 0.0, 9.5, 31.2, 39.5)
    m.box("stone_cream", x1, 18.2, 9.5, 10.1, 31.2, 39.7)
    m.box("stone_cream", x1, 18.2, 0.0, 1.2, 31.2, 39.7)
    pane(m, "window", lambda a, b, c: (14.6 + a, b, c), -0.6, 0.6, 3.0, 5.4, 39.54)


def san_agustin_build(m):
    san_agustin_real(m)
    finish(m, SA_ID)


SA_LAT2, SA_LON2 = origin_at(san_agustin_build, SA_ID, SA_LAT, SA_LON, SA_HEADING)


@landmark(
    SA_ID, "San Agustin Church",
    "The oldest stone church of the Philippines, in Intramuros, Manila, begun in 1571 and built in stone from 1586: a baroque front of two "
    "storeys of paired columns under a pediment, and the one of its two bell towers that earthquakes have left, 28 m high.",
    "San Agustin Church",
    dict(latitude=SA_LAT2, longitude=SA_LON2, heading_deg=SA_HEADING, osm="way/89571506"),
    storeys=1, jobs=20, basement_levels=0, depth_m=4.0)
def san_agustin(m):
    san_agustin_build(m)


# The church and the museum in its monastery: hours, ticket (in euros) and capacity are estimates.
attraction(SA_ID, "landmark", 1500, 8, 17, "daily", 3, 60, False)


# =============================================================================
# Rizal Monument, Manila
# =============================================================================

RZ_ID = "rizal-monument"
RZ_LAT, RZ_LON = 14.5817945, 120.9770257     # the middle of its base (OSM relation 18787903)
RZ_HEADING = 241.3                           # its axis; it faces the flagpole and the bay, west-south-west
RZ_H = 12.7                                  # OSM height of the obelisk (none in Wikidata)
RZ_BASE = [(3.2, 1.35), (1.7, 3.1), (-1.7, 3.1), (-3.2, 1.35), (-3.2, -1.35), (-1.7, -3.1), (1.7, -3.1), (3.2, -1.35)]    # the base's outline (OSM)


def rz_figure(m, x, z, y, h, deg=0.0, seated=False):
    """A plain bronze figure h metres high: a coat, shoulders, arms and a head, no face or detail."""
    P = placer(x, z, deg)
    if seated:
        pbox(m, "bronze", P, -0.3 * h, 0.3 * h, y, y + 0.42 * h, -0.2 * h, 0.35 * h)
        q = P(0.0, 0.0, -0.05 * h)
        m.frustum("bronze", q[0], q[2], 0.24 * h, 0.2 * h, y + 0.4 * h, y + 0.78 * h, seg=8)
        m.ellipsoid("bronze", q[0], y + 0.89 * h, q[2], 0.1 * h, 0.12 * h, 0.1 * h, seg=8, rings=5)
        return
    m.frustum("bronze", x, z, 0.17 * h, 0.13 * h, y, y + 0.55 * h, seg=8)
    m.frustum("bronze", x, z, 0.13 * h, 0.16 * h, y + 0.55 * h, y + 0.8 * h, seg=8)
    m.frustum("bronze", x, z, 0.16 * h, 0.05 * h, y + 0.8 * h, y + 0.86 * h, seg=8)
    m.ellipsoid("bronze", x, y + 0.93 * h, z, 0.065 * h, 0.08 * h, 0.07 * h, seg=8, rings=5)
    for s in (-1, 1):
        m.beam("bronze", P(s * 0.17 * h, y + 0.78 * h, 0.0), P(s * 0.18 * h, y + 0.56 * h, 0.04 * h), 0.075 * h)
        m.beam("bronze", P(s * 0.18 * h, y + 0.56 * h, 0.04 * h), P(s * 0.03 * h, y + 0.6 * h, 0.16 * h), 0.065 * h)


def rizal_real(m):
    grow = lambda f: [(x * f, z * f) for x, z in RZ_BASE]
    # granite steps, then the pedestal's stages narrowing to the obelisk's foot at 6 m
    for f, y0, y1 in ((1.0, 0.0, 0.3), (0.92, 0.3, 0.6), (0.85, 0.6, 0.9)):
        ring_prism(m, "granite", 0.0, 0.0, grow(f), y0, y1)
    ring_prism(m, "granite_dark", 0.0, 0.0, grow(0.74), 0.9, 1.3)
    sq_frustum(m, "granite", 0.0, 0.0, 1.62, 1.5, 1.3, 3.2)
    m.box("granite_dark", -1.68, 1.68, 3.2, 3.45, -1.68, 1.68)
    sq_frustum(m, "granite", 0.0, 0.0, 1.2, 1.1, 3.45, 5.6)
    m.box("granite_dark", -1.25, 1.25, 5.6, 5.8, -1.25, 1.25)
    m.box("granite", -0.95, 0.95, 5.8, 6.0, -0.95, 0.95)
    # the obelisk to 12.7 m, with three gilded stars below its point
    sq_frustum(m, "granite", 0.0, 0.0, 0.8, 0.52, 6.0, 11.7)
    sq_frustum(m, "granite", 0.0, 0.0, 0.52, 0.0, 11.7, RZ_H)
    for k in range(3):
        y = 11.2 - 0.62 * k
        v = 0.8 - 0.28 * (y - 6.0) / 5.7 + 0.03
        star5 = [(0.24 if j % 2 == 0 else 0.1) for j in range(10)]
        for j in range(10):
            a, b = 2 * math.pi * j / 10, 2 * math.pi * (j + 1) / 10
            ra, rb = star5[j], star5[(j + 1) % 10]
            m.face("gold", [(0.0, y, v), (ra * math.sin(a), y + ra * math.cos(a), v), (rb * math.sin(b), y + rb * math.cos(b), v)], (0.0, y, v - 1.0))
    # Rizal in his overcoat before the obelisk, on a ledge of the pedestal; a mother and child, two boys and the back group below
    pbox(m, "granite", placer(0.0, 0.0, 0.0), -0.65, 0.65, 3.45, 4.1, 1.0, 2.05 - 0.4)
    rz_figure(m, 0.0, 1.42, 4.1, 2.9)
    P = placer(0.0, 0.0, 0.0)
    for deg, size in ((90.0, 1.75), (270.0, 1.75), (180.0, 1.5)):
        q = placer(0.0, 0.0, deg)(0.0, 0.0, 1.85)
        rz_figure(m, q[0], q[2], 1.3, size, deg, seated=True)
        if deg != 180.0:
            q = placer(0.0, 0.0, deg)(0.45, 0.0, 2.05)
            rz_figure(m, q[0], q[2], 1.3, 0.95, deg, seated=True)
    pane(m, "bronze", P, -0.7, 0.7, 1.8, 2.7, 1.64)


def rizal_build(m):
    rizal_real(m)
    finish(m, RZ_ID)


RZ_LAT2, RZ_LON2 = origin_at(rizal_build, RZ_ID, RZ_LAT, RZ_LON, RZ_HEADING)


@landmark(
    RZ_ID, "Rizal Monument",
    "The memorial to José Rizal in Rizal Park, Manila, over his grave: a granite obelisk 12.7 m high with three gilded stars, and "
    "before it a bronze figure of him in his overcoat.",
    "Rizal Monument",
    dict(latitude=RZ_LAT2, longitude=RZ_LON2, heading_deg=RZ_HEADING, osm="relation/18787903"),
    storeys=1, jobs=4, basement_levels=0, depth_m=2.0)
def rizal(m):
    rizal_build(m)


# In an open park: free and always open (an estimate).
attraction(RZ_ID, "landmark", 5000, 0, 24, "daily", 0, 20, True)


# =============================================================================
# Masjid Sultan, Singapore
# =============================================================================

MS_ID = "masjid-sultan"
MS_LAT, MS_LON = 1.30222, 103.8589901        # the middle of the outline (OSM way 155990076)
MS_HEADING = 113.6                           # the front, on Muscat Street, faces east-south-east (the outline's axis)
MS_H = 29.0                                  # OSM height of the domes and the minarets (none in Wikidata)
MS_X = -0.7                                  # the building's axis, from that middle
MS_DOMES = (23.2, -26.0)                     # the two onion domes along the axis (OSM ways 1165450378 and 694102549)
MS_MINARETS = [(17.7, 21.7), (-18.8, 21.7), (17.5, -21.7), (-18.2, -21.7)]    # ways 1165450374, 685610171, ...373 and ...372
MS_WALL = 12.0                               # the walls, and the parapet pinnacles on them to 16 m (OSM)


def ms_pinnacle(m, x, z):
    m.cbox("mosque_cream", x, z, 0.9, 0.9, MS_WALL, MS_WALL + 2.2)
    m.cbox("mosque_trim", x, z, 1.1, 1.1, MS_WALL + 2.2, MS_WALL + 2.5)
    m.frustum("mosque_cream", x, z, 0.5, 0.0, MS_WALL + 2.5, MS_WALL + 4.0, seg=6)


def ms_dome(m, x, z):
    """An onion dome from 17 m to 29 m: its drum with the dark band of bottle ends, the gold bulb, the crescent's mast."""
    m.frustum("mosque_cream", x, z, 4.6, 4.6, 17.0, 18.2, seg=20)
    m.frustum("bottle_band", x, z, 4.66, 4.66, 18.2, 19.1, seg=20)
    lathe(m, "gold", x, z, [(19.1, 4.55), (20.2, 5.1), (21.4, 5.25), (22.7, 4.9), (23.9, 4.0), (24.9, 2.8), (25.8, 1.55), (26.6, 0.65), (27.4, 0.25)], seg=20)
    m.frustum("gold", x, z, 0.12, 0.05, 27.4, MS_H, seg=6)
    m.ellipsoid("gold", x, 27.9, z, 0.3, 0.3, 0.3, seg=6, rings=4)


def ms_minaret(m, x, z):
    m.cbox("mosque_cream", x, z, 3.3, 3.3, 0.0, 12.0)
    m.frustum("mosque_cream", x, z, 1.5, 1.4, 12.0, 25.6, seg=8)
    for y, r in ((12.0, 2.0), (17.6, 2.1), (23.0, 2.0)):
        m.frustum("mosque_trim", x, z, r * 0.8, r, y, y + 0.5, seg=8)
        m.frustum("mosque_cream", x, z, r, r, y + 0.5, y + 1.2, seg=8)
    for k in range(4):
        P = placer(x, z, 90.0 * k)
        for y0, y1 in ((3.0, 5.4), (7.6, 10.0)):
            arch_pane(m, "window", P, 0.0, y0, y1, 0.45, 1.69, pointed=True)
        for y0 in (14.0, 19.6):
            arch_pane(m, "window", P, 0.0, y0, y0 + 2.4, 0.32, 1.43, pointed=True)
    m.frustum("mosque_trim", x, z, 1.7, 1.7, 25.6, 26.0, seg=8)
    lathe(m, "gold", x, z, [(26.0, 1.35), (26.6, 1.5), (27.3, 1.25), (27.9, 0.6), (28.3, 0.15), (MS_H, 0.0)], seg=10)


def ms_wall(m, P, u0, u1, v, n, doors=()):
    """A wall's openings: n bays between u0 and u1, a tall arched window over a low one in each; doors: the bays with doors."""
    for k in range(n):
        u = u0 + (u1 - u0) * (k + 0.5) / n
        w = min(1.25, (u1 - u0) / n * 0.32)
        arch_pane(m, "mosque_trim", P, u, 6.4, 10.9, w + 0.3, v + 0.04, pointed=True)
        arch_pane(m, "window", P, u, 6.7, 10.5, w, v + 0.08, pointed=True)
        arch_pane(m, "mosque_trim", P, u, 0.0 if k in doors else 1.2, 5.2, w + 0.3, v + 0.04, pointed=True)
        arch_pane(m, "door" if k in doors else "window", P, u, 0.0 if k in doors else 1.5, 4.8, w, v + 0.08, pointed=True)


def masjid_sultan_real(m):
    X = MS_X
    # the prayer hall and its aisles (OSM part 1165450369, to 12 m), with the wings on its two sides
    m.box("mosque_cream", -17.25, 16.4, 0.0, MS_WALL, -20.5, 23.3)
    m.box("mosque_cream", -22.1, 20.8, 0.0, MS_WALL, -4.5, 9.2)
    for a in ((-17.55, 16.7, -20.8, 23.6), (-22.4, 21.1, -4.8, 9.5)):
        m.box("mosque_trim", a[0], a[1], 5.6, 6.0, a[2], a[3])
        m.box("mosque_trim", a[0], a[1], MS_WALL - 0.9, MS_WALL - 0.3, a[2], a[3])
        m.box("mosque_cream", a[0] + 0.3, a[1] - 0.3, MS_WALL, MS_WALL + 0.1, a[2] + 0.3, a[3] - 0.3)
    # a parapet round the roof, with its pinnacles (OSM maps 28), and the raised hall's metal roof to 16 m
    for x0, x1, z0, z1 in ((-17.25, 16.4, 22.9, 23.3), (-17.25, 16.4, -20.5, -20.1), (-17.25, -16.85, -20.1, -4.5), (-17.25, -16.85, 9.2, 22.9),
                           (16.0, 16.4, -20.1, -4.5), (16.0, 16.4, 9.2, 22.9), (-22.1, -21.7, -4.5, 9.2), (20.4, 20.8, -4.5, 9.2),
                           (-21.7, -16.85, -4.5, -4.1), (-21.7, -16.85, 8.8, 9.2), (16.0, 20.4, -4.5, -4.1), (16.0, 20.4, 8.8, 9.2)):
        m.box("mosque_cream", x0, x1, MS_WALL, MS_WALL + 1.1, z0, z1)
    for x in (-16.8, 16.0):
        for z in (-15.6, -10.0, 14.0, 18.4):
            ms_pinnacle(m, x, z)
    for x in (-21.65, 20.35):
        for z in (-4.05, 0.2, 4.5, 8.75):
            ms_pinnacle(m, x, z)
    for x in (-13.8, 12.6):
        for z in (22.85, -20.05):
            ms_pinnacle(m, x, z)
    m.box("mosque_cream", X - 7.6, X + 7.6, MS_WALL, 13.6, -20.5, 17.5)
    m.gable_roof("mosque_roof", X - 8.1, X + 8.1, -20.5, 17.5, 13.6, 2.4, along="z")
    # the porches of the two wings (OSM parts 1165450370 and 1165450371, to 5 m)
    for x0, x1, s in ((20.8, 25.9, 1), (-28.2, -22.1, -1)):
        m.box("mosque_cream", x0, x1, 4.0, 5.0, -4.3, 9.2)
        m.box("mosque_trim", x0 - 0.2, x1 + 0.2, 4.6, 5.05, -4.5, 9.4)
        xo = x1 - 0.35 if s == 1 else x0 + 0.35
        for z in (-3.9, -0.6, 2.45, 5.5, 8.8):
            m.cbox("mosque_cream", xo, z, 0.7, 0.7, 0.0, 4.0)
        for z in (-3.9, 8.8):
            m.cbox("mosque_cream", (x0 + x1) / 2, z, 0.7, 0.7, 0.0, 4.0)
    # the two end blocks (17 m) with an onion dome on each, and the square turrets beside them with small gold domes
    for s, z0, z1, zt0, zt1, zd in ((1, 17.5, 28.5, 23.3, 28.5, MS_DOMES[0]), (-1, -31.5, -20.5, -25.8, -20.5, MS_DOMES[1])):
        m.box("mosque_cream", X - 5.45, X + 5.45, 0.0, 17.0, z0, z1)
        m.box("mosque_trim", X - 5.75, X + 5.75, 16.2, 16.7, z0 - 0.3, z1 + 0.3)
        m.box("mosque_trim", X - 5.75, X + 5.75, 11.1, 11.6, z0 - 0.3 if s < 0 else 23.0, z1 + 0.3 if s > 0 else -20.2)
        for sx in (-1, 1):
            for z in (z0 + 0.5, z1 - 0.5):
                m.frustum("mosque_cream", X + sx * 4.95, z, 0.55, 0.0, 17.0, 19.2, seg=6)
        ms_dome(m, X - 0.0, zd)
        for sx in (-1, 1):
            xa, xb = sorted((X + sx * 5.45, X + sx * 10.8))
            m.box("mosque_cream", xa, xb, 0.0, 14.6, zt0, zt1)
            m.box("mosque_trim", xa - 0.2, xb + 0.2, 14.0, 14.5, zt0 - 0.2, zt1 + 0.2)
            m.box("mosque_trim", xa - 0.15, xb + 0.15, 5.6, 6.0, zt0 - 0.15, zt1 + 0.15)
            cx, cz = (xa + xb) / 2, (zt0 + zt1) / 2
            m.frustum("mosque_cream", cx, cz, 1.9, 1.9, 14.6, 15.6, seg=10)
            lathe(m, "gold", cx, cz, [(15.6, 1.75), (16.1, 1.9), (16.9, 1.6), (17.6, 0.8), (18.1, 0.2), (19.0, 0.0)], seg=10)
    for x, z in MS_MINARETS:
        ms_minaret(m, x, z)
    # the openings: the front's great arch and doors, the back, and the sides
    F, B = placer(X, 0.0, 0.0), placer(X, 0.0, 180.0)
    for P, v, vt in ((F, 28.5, 28.5), (B, 31.5, 25.8)):
        arch_pane(m, "mosque_trim", P, 0.0, 6.4, 15.2, 3.4, v + 0.04, pointed=True)
        arch_pane(m, "window", P, 0.0, 6.8, 14.6, 2.9, v + 0.08, pointed=True)
        for u in (-1.0, 1.0):
            pane(m, "mosque_trim", P, u - 0.12, u + 0.12, 6.8, 12.4, v + 0.12)
        pane(m, "mosque_trim", P, -2.9, 2.9, 10.0, 10.3, v + 0.12)
        for u in (-3.5, 0.0, 3.5):
            arch_pane(m, "mosque_trim", P, u, 0.0, 5.3, 1.35, v + 0.04, pointed=True)
            arch_pane(m, "door", P, u, 0.0, 4.9, 1.05, v + 0.08, pointed=True)
        for s in (-1, 1):
            ms_wall(m, P, s * 8.12 - 2.2, s * 8.12 + 2.2, vt, 1)
            arch_pane(m, "window", P, s * 8.12, 11.4, 13.6, 0.8, vt + 0.05, pointed=True)
    pbox(m, "mosque_trim", F, -5.45, 5.45, 0.0, 0.0 + 0.25, 28.5, 30.0)
    for deg, ends in ((90.0, 16.4), (270.0, 17.25)):
        P = placer(0.0, 0.0, deg)
        s = 1.0 if deg == 90.0 else -1.0
        for za, zb, n in ((-19.8, -4.9, 4), (9.6, 19.6, 3)):
            u0, u1 = sorted((-s * za, -s * zb))
            ms_wall(m, P, u0, u1, ends, n)
        u0, u1 = sorted((s * 4.1, -s * 8.8))
        ms_wall(m, P, u0, u1, 20.8 if deg == 90.0 else 22.1, 4, doors=(1, 2))


def masjid_sultan_build(m):
    masjid_sultan_real(m)
    finish(m, MS_ID)


MS_LAT2, MS_LON2 = origin_at(masjid_sultan_build, MS_ID, MS_LAT, MS_LON, MS_HEADING)


@landmark(
    MS_ID, "Masjid Sultan",
    "The Sultan Mosque of Kampong Glam in Singapore, finished in 1932: a cream prayer hall between two end blocks, each under a "
    "golden onion dome on a dark band of glass bottle ends, with slim minarets at its corners.",
    "Sultan Mosque",
    dict(latitude=MS_LAT2, longitude=MS_LON2, heading_deg=MS_HEADING, osm="way/155990076"),
    storeys=2, jobs=20, basement_levels=0, depth_m=4.0)
def masjid_sultan(m):
    masjid_sultan_build(m)


# OSM opening_hours Mo-Th and Sa-Su 10:00-12:00 and 14:00-16:00 (no visits on Fridays): one opening here, 10:00 to 16:00; the
# capacity is an estimate; free.
attraction(MS_ID, "landmark", 2000, 10, 16, "sat-thu", 0, 30, False)


# =============================================================================
# Penang Bridge, in pieces
# =============================================================================

PB_ID = "penang-bridge"
# The middle line between the two motorcycle lanes (OSM ways 762641599 and 762641598) from the end of the westbound motorway's bridge
# way at the island to the end of both carriageways' bridge ways on the mainland, thinned to 0.6 m.
PB_LINE = [
    (5.3580185, 100.3202593), (5.3550381, 100.3397215), (5.3538381, 100.3473950), (5.3521222, 100.3588277), (5.3515225, 100.3627561),
    (5.3514245, 100.3634735), (5.3513493, 100.3641935), (5.3512895, 100.3649146), (5.3512586, 100.3654573), (5.3512402, 100.3661823),
    (5.3512490, 100.3669052), (5.3512820, 100.3676311), (5.3513328, 100.3683503), (5.3530341, 100.3857922), (5.3532213, 100.3875921),
    (5.3533125, 100.3881222), (5.3534490, 100.3886547), (5.3536273, 100.3891680), (5.3538449, 100.3896648), (5.3540116, 100.3899866),
    (5.3541036, 100.3901444), (5.3543973, 100.3906016), (5.3547352, 100.3910289), (5.3549848, 100.3913050)]
PB_TOWERS = (2821.0, 3046.0)                 # the pylons on that line: 225 m apart (OSM nodes 5715034381 to 5715034384)
PB_SIDE = 107.5                              # the side spans (published)
PB_MAIN = (PB_TOWERS[0] - PB_SIDE, PB_TOWERS[1] + PB_SIDE)
PB_MID = (PB_TOWERS[0] + PB_TOWERS[1]) / 2
PB_TOWER_H = 101.0                           # the pylons' tops above the sea (OSM height)
PB_CLEAR = 33.0                              # clearance under the main span (published)
PB_DEPTH = 2.5                               # road to the girders' underside (estimate)
PB_TOP = PB_CLEAR + PB_DEPTH
PB_LOW = 8.0                                 # the road on the low viaducts (estimate)
PB_GRADE = 0.03                              # the ramps up to the main span (estimate)
PB_FAST = 3977.6                             # from here east the eastbound road is signed 80 km/h, not 70 (OSM ways 706111877, 336762725)
PB_ROAD_X, PB_LANE = 5.6, 3.2                # each carriageway's middle, and its three lanes' width
PB_MOTO_X, PB_MOTO_W = 11.6, 2.5             # each motorcycle lane's middle and width
PB_EDGE = 12.95                              # the deck's half width (the OSM outline: about 13.3)
PB_OLD_EDGE, PB_OLD_LANE = 9.65, 3.5         # the viaducts as built in 1985: half width, and the width of their two lanes (estimates)
PB_LEG_X = 14.2                              # the pylons' legs: OSM's nodes 13.5 m from the line, set clear of the motorcycle lanes


# The game's map has 111 320 m to a degree (AssetLocation.MetresPerDegree), not PER_DEGREE's 111 195: the pieces are laid out in the
# game's metres, 0.11 per cent longer, or two pieces placed by their [location] would stand up to 1.9 m apart where they join.
GAME_SCALE = 111320.0 / PER_DEGREE      # as landmark_kit.GAME_SCALE


class Sweep:
    """A smooth line through latitude and longitude points, in metres (east, north) from the first: its corners rounded by
    averaging 50 m each way. frame() gives a piece's place(s, x): the point s metres along the line and x to its right, at a right
    angle to it, so that whatever is drawn at one s from two pieces meets."""

    STEP = 10.0
    REACH = 5

    def __init__(self, pts):
        self.origin = pts[0]
        raw = [offset(self.origin, p) for p in pts]
        cum = [0.0]
        for a, b in zip(raw, raw[1:]):
            cum.append(cum[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))
        self.length = cum[-1]
        n = int(self.length // self.STEP)
        fine = []
        for k in range(n + 1):
            s, i = self.length * k / n, 0
            while i < len(raw) - 2 and s > cum[i + 1]:
                i += 1
            f = (s - cum[i]) / (cum[i + 1] - cum[i])
            fine.append((raw[i][0] + (raw[i + 1][0] - raw[i][0]) * f, raw[i][1] + (raw[i + 1][1] - raw[i][1]) * f))
        self.pts = []
        for k in range(n + 1):
            r = min(self.REACH, k, n - k)
            win = fine[k - r:k + r + 1]
            self.pts.append((round(math.fsum(p[0] for p in win) / len(win), 6), round(math.fsum(p[1] for p in win) / len(win), 6)))
        self.n = n

    def centre(self, s):
        t = min(max(s / self.length, 0.0), 1.0) * self.n
        i = min(int(t), self.n - 1)
        a, b = self.pts[i], self.pts[i + 1]
        return (a[0] + (b[0] - a[0]) * (t - i), a[1] + (b[1] - a[1]) * (t - i))

    def right(self, s):
        """The unit vector to the right of the line at s, from the points 15 m either side."""
        a, b = self.centre(max(s - 15.0, 0.0)), self.centre(min(s + 15.0, self.length))
        d = math.hypot(b[0] - a[0], b[1] - a[1])
        return ((b[1] - a[1]) / d, -(b[0] - a[0]) / d)

    def frame(self, s0, s1):
        """The chord of a stretch: its middle (latitude, longitude), its bearing to the hundredth, and (s, x) to the model's
        real axes about that middle, in the game's metres (GAME_SCALE along the line; the cross-section keeps its size)."""
        a, b = self.centre(s0), self.centre(s1)
        heading = round(math.degrees(math.atan2(b[0] - a[0], b[1] - a[1])) % 360.0, 2)
        h = math.radians(heading)
        c, sn = math.cos(h), math.sin(h)
        me, mn = (a[0] + b[0]) / 2, (a[1] + b[1]) / 2

        def place(s, x):
            p, r = self.centre(s), self.right(s)
            e, n = (p[0] - me) * GAME_SCALE + r[0] * x, (p[1] - mn) * GAME_SCALE + r[1] * x
            return (e * c - n * sn, e * sn + n * c)

        return move(self.origin[0], self.origin[1], me, mn), heading, place


PB_SWEEP = Sweep(PB_LINE)
PB_LEN = PB_SWEEP.length


def pb_road(s):
    """The road's level: a parabola over the main bridge, 3 % ramps down from it, and the low viaducts, joined by a sag 160 m long."""
    d = abs(s - PB_MID)
    half = (PB_MAIN[1] - PB_MAIN[0]) / 2
    drop = PB_GRADE * half / 2
    if d <= half:
        return PB_TOP - drop * (d / half) ** 2
    foot = half + (PB_TOP - drop - PB_LOW) / PB_GRADE           # where the ramp would meet the low road
    u = foot + 80.0 - d
    if u <= 0.0:
        return PB_LOW
    return PB_LOW + PB_GRADE * u * u / 320.0 if u < 160.0 else PB_TOP - drop - PB_GRADE * (d - half)


def pb_piers(s0, s1, n):
    return [s0 + (s1 - s0) * k / n for k in range(n + 1)]


def pb_strip(m, mat, place, stations, x0, x1, lo, hi):
    """A bar along the line from x0 to x1, its bottom and top lo and hi above the road, closed at its two ends only."""
    rings = []
    for s in stations:
        y = pb_road(s)
        (ax, az), (bx, bz) = place(s, x0), place(s, x1)
        rings.append([(ax, y + lo, az), (bx, y + lo, bz), (bx, y + hi, bz), (ax, y + hi, az)])
    for a, b in zip(rings, rings[1:]):
        c = tuple(math.fsum(p[i] for p in a + b) / 8 for i in range(3))
        for i in range(4):
            j = (i + 1) % 4
            m.face(mat, [a[i], a[j], b[j], b[i]], c)
    for ring, other in ((rings[0], rings[1]), (rings[-1], rings[-2])):
        m.face(mat, ring, tuple(math.fsum(p[i] for p in other) / 4 for i in range(3)))


def pb_mark(m, place, s0, s1, x, w=0.15):
    """A painted line on the road, flat, from s0 to s1."""
    y0, y1 = pb_road(s0) + 0.03, pb_road(s1) + 0.03
    p = [(place(s0, x - w / 2), y0), (place(s0, x + w / 2), y0), (place(s1, x + w / 2), y1), (place(s1, x - w / 2), y1)]
    m.face("trim_white", [(q[0], y, q[1]) for q, y in p], (p[0][0][0], y0 - 5.0, p[0][0][1]))


def pb_block(m, mat, place, s, along, x0, x1, y0, y1, side=0):
    """A block across the line at s: x0 to x1, `along` metres long. side 1 or -1: only its half after s, or before it."""
    a, b = place(s, x0), place(s, x1)
    d = math.hypot(b[0] - a[0], b[1] - a[1])
    ux, uz = (b[0] - a[0]) / d, (b[1] - a[1]) / d
    vx, vz = -uz * along / 2, ux * along / 2
    v0, w0 = (0.0, 0.0) if side > 0 else (-vx, -vz)
    v1, w1 = (0.0, 0.0) if side < 0 else (vx, vz)
    q = [(a[0] + v0, a[1] + w0), (b[0] + v0, b[1] + w0), (b[0] + v1, b[1] + w1), (a[0] + v1, a[1] + w1)]
    p = [(x, y0, z) for x, z in q] + [(x, y1, z) for x, z in q]
    m.solid(mat, p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])


def pb_deck(m, pid, place, piers, main, old=False):
    if old:
        return pb_deck_1985(m, pid, place, piers, main)
    stations = [piers[0]]
    for a, b in zip(piers, piers[1:]):
        stations += [(a + b) / 2, b]
    line = lambda mat, x0, x1, lo, hi: pb_strip(m, mat, place, stations, x0, x1, lo, hi)
    line("concrete", -PB_EDGE, PB_EDGE, -0.5, -0.06)
    for s in (-1, 1):
        for mat, a, b, lo, hi in (("asphalt", 0.45, 10.35, -0.06, 0.0), ("asphalt", 10.6, 12.7, -0.06, 0.0),
                                  ("concrete_light", 10.35, 10.6, -0.06, 0.85), ("concrete_light", 12.7, PB_EDGE, -0.06, 1.0)):
            a, b = sorted((s * a, s * b))
            line(mat, a, b, lo, hi)
        if main:                                                   # the main bridge's concrete edge beams, the stays' anchorage
            a, b = sorted((s * 10.4, s * PB_EDGE))
            line("concrete", a, b, -PB_DEPTH, -0.5)
    line("concrete_light", -0.45, 0.45, -0.06, 0.9)
    if main:
        for k in range(1, 44):
            s = piers[0] + (piers[-1] - piers[0]) * k / 44
            pb_block(m, "concrete_dark", place, s, 0.5, -10.4, 10.4, pb_road(s) - 1.7, pb_road(s) - 0.5)
    else:
        for x in (-10.8, -6.5, -2.2, 2.2, 6.5, 10.8):                # the viaduct's beams
            line("concrete", x - 0.45, x + 0.45, -PB_DEPTH, -0.5)
    # the lane lines, and a lamp over the median at mid-span (OSM: lit)
    for a, b in zip(stations, stations[1:]):
        for s in (-1, 1):
            for x in (PB_ROAD_X - 1.5 * PB_LANE, PB_ROAD_X + 1.5 * PB_LANE):
                pb_mark(m, place, a, b, s * x)
            for x in (PB_ROAD_X - 0.5 * PB_LANE, PB_ROAD_X + 0.5 * PB_LANE):
                pb_mark(m, place, a + (b - a) * 0.15, a + (b - a) * 0.38, s * x)
                pb_mark(m, place, a + (b - a) * 0.65, a + (b - a) * 0.88, s * x)
    pb_lamps(m, pid, place, piers)


def pb_deck_1985(m, pid, place, piers, main):
    """The deck before the widening: two lanes each way on the viaducts, three on the main span; no lanes for motorcycles."""
    stations = [piers[0]]
    for a, b in zip(piers, piers[1:]):
        stations += [(a + b) / 2, b]
    line = lambda mat, x0, x1, lo, hi: pb_strip(m, mat, place, stations, x0, x1, lo, hi)
    edge = PB_EDGE if main else PB_OLD_EDGE
    line("concrete", -edge, edge, -0.5, -0.06)
    line("concrete_light", -0.45, 0.45, -0.06, 0.9)
    for s in (-1, 1):
        for mat, a, b, lo, hi in (("asphalt", 0.45, edge - 0.25, -0.06, 0.0), ("concrete_light", edge - 0.25, edge, -0.06, 1.0)):
            a, b = sorted((s * a, s * b))
            line(mat, a, b, lo, hi)
        if main:
            a, b = sorted((s * 10.4, s * PB_EDGE))
            line("concrete", a, b, -PB_DEPTH, -0.5)
    if main:
        for k in range(1, 44):
            s = piers[0] + (piers[-1] - piers[0]) * k / 44
            pb_block(m, "concrete_dark", place, s, 0.5, -10.4, 10.4, pb_road(s) - 1.7, pb_road(s) - 0.5)
    else:
        for x in (-8.4, -4.2, 0.0, 4.2, 8.4):                          # the viaduct's beams
            line("concrete", x - 0.45, x + 0.45, -PB_DEPTH, -0.5)
    solid = 1.5 * PB_LANE if main else PB_OLD_LANE
    for a, b in zip(stations, stations[1:]):
        for s in (-1, 1):
            for x in (PB_ROAD_X - solid, PB_ROAD_X + solid):
                pb_mark(m, place, a, b, s * x)
            for x in ((PB_ROAD_X - 0.5 * PB_LANE, PB_ROAD_X + 0.5 * PB_LANE) if main else (PB_ROAD_X,)):
                pb_mark(m, place, a + (b - a) * 0.15, a + (b - a) * 0.38, s * x)
                pb_mark(m, place, a + (b - a) * 0.65, a + (b - a) * 0.88, s * x)
    pb_lamps(m, pid, place, piers)


def pb_lamps(m, pid, place, piers):
    """The lamps over the median, one a viaduct's span."""
    for a, b in zip(piers, piers[1:]):
        n = max(1, int(round((b - a) / 40.0)))
        for k in range(n):
            s = a + (b - a) * (k + 0.5) / n
            y = pb_road(s) + 0.9
            pb_block(m, "steel", place, s, 0.2, -0.1, 0.1, y, y + 10.0)
            pb_block(m, "steel", place, s, 0.14, -2.3, 2.3, y + 10.0, y + 10.15)
            for x in (-2.2, 2.2):
                pb_block(m, "light_warm", place, s, 0.35, x - 0.55, x + 0.55, y + 9.85, y + 10.0)
            x, z = place(s, 0.0)
            lamp_light(pid, x, y + 9.9, z)


def pb_side(piers, s):
    """Which part of the pier at s a piece draws: 0 the whole; where it meets the next piece there is one pier, and each draws the
    half under its own deck (1 the half after s, -1 the half before it), as the Dona Ana and Great Seto bridges' pieces do."""
    if s == piers[0] and s > 1.0:
        return 1
    return -1 if s == piers[-1] and s < PB_LEN - 1.0 else 0


def pb_narrow(s, old, main):
    """Whether the pier at s is a viaduct's of 1985; those at the main span's ends carry its wider deck too."""
    return old and not main and min(abs(s - e) for e in PB_MAIN) > 1.0


def pb_pier(m, place, s, old=False, side=0):
    """A viaduct's pier: a crosshead on four columns (three before the widening), on a pile cap at the water; side: see pb_side."""
    y = pb_road(s) - PB_DEPTH

    def block(mat, along, x0, x1, y0, y1):
        pb_block(m, mat, place, s, along, x0, x1, y0, y1, side)

    if old:
        block("concrete", 2.2, -9.2, 9.2, y - 1.5, y)
        for x in (-6.4, 0.0, 6.4):
            block("concrete", 1.5, x - 0.75, x + 0.75, 1.4, y - 1.5)
        block("concrete_dark", 4.6, -9.4, 9.4, -0.6, 1.4)
        block("concrete_dark", 3.2, -8.2, 8.2, -6.0, -0.6)
        return
    block("concrete", 2.2, -12.2, 12.2, y - 1.5, y)
    for x in (-9.6, -3.2, 3.2, 9.6):
        block("concrete", 1.5, x - 0.75, x + 0.75, 1.4, y - 1.5)
    block("concrete_dark", 4.6, -12.6, 12.6, -0.6, 1.4)
    block("concrete_dark", 3.2, -11.4, 11.4, -6.0, -0.6)


def pb_pylon(m, pid, place, s):
    """A pylon: two legs that stand free above the road, tied under it, on their caps in the water."""
    y = pb_road(s) - PB_DEPTH
    pb_block(m, "concrete_dark", place, s, 17.0, -21.0, 21.0, -6.0, 3.0)
    pb_block(m, "concrete", place, s, 4.2, -PB_LEG_X, PB_LEG_X, y - 5.0, y - 0.6)
    for side in (-1, 1):
        for x0, x1, along0, along1, y0, y1 in ((3.2, 2.5, 6.0, 5.2, 3.0, y), (2.5, 2.3, 5.2, 3.6, y, PB_TOWER_H - 1.0)):
            p = []
            for w, along, yy in ((x0, along0, y0), (x1, along1, y1)):
                c = side * PB_LEG_X + (side * (w - 2.5) / 2 if w > 2.5 else 0.0)
                a, b = place(s, c - w / 2), place(s, c + w / 2)
                d = math.hypot(b[0] - a[0], b[1] - a[1])
                vx, vz = -(b[1] - a[1]) / d * along / 2, (b[0] - a[0]) / d * along / 2
                p += [(a[0] - vx, yy, a[1] - vz), (b[0] - vx, yy, b[1] - vz), (b[0] + vx, yy, b[1] + vz), (a[0] + vx, yy, a[1] + vz)]
            m.solid("concrete_light", p, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)])
        x, z = place(s, side * PB_LEG_X)
        beacon(pid, m, x, PB_TOWER_H - 1.0, z)
        # the harp of stays: twelve each way, to the edge beam
        for way in (-1, 1):
            for k in range(12):
                reach = 13.0 + 8.2 * k
                top = pb_road(s) + 12.0 + (PB_TOWER_H - 4.0 - pb_road(s) - 12.0) * k / 11
                t = s + way * reach
                a, b = place(s + way * 1.4, side * (PB_LEG_X - 0.6)), place(t, side * (PB_EDGE - 0.1))
                m.beam("steel", (a[0], top, a[1]), (b[0], pb_road(t) + 0.9, b[1]), 0.24)


def pb_tables(place, piers, main, at, old=False):
    s0, s1 = piers[0], piers[-1]
    narrow = old and not main
    mid = sorted(set(piers) | ({s0 + (s1 - s0) * k / 12 for k in range(13)} if main else set()))
    solids = []
    for s in piers:
        if s in PB_TOWERS:
            for side in (-1, 1):
                x, z = at(*place(s, side * PB_LEG_X))
                solids.append((x, z, 2.4, 3.2, PB_TOWER_H))
        else:
            side = pb_side(piers, s)
            half = 1.15 if side else 2.3
            x, z = at(*place(s + side * half, 0.0))
            solids.append((x, z, 9.4 if pb_narrow(s, old, main) else 12.6, half, pb_road(s) - PB_DEPTH - 1.5))
    deck = []
    for s in mid:
        x, z = at(*place(s, 0.0))
        deck.append((x, z, pb_road(s) - PB_DEPTH))
    out = ["[clearance]", f"solids = {rows(solids)}", f"deck = {rows(deck)}", f"deck_half_width_m = {num(PB_OLD_EDGE if narrow else PB_EDGE)}", "deck_x = 0.0",
           f"deck_depth_m = {num(PB_DEPTH + 1.0)}", ""]

    def line(x, back):
        pts = []
        for s in (reversed(mid) if back else mid):
            gx, gz = at(*place(s, x))
            pts.append((gx, pb_road(s), gz))
        return rows(pts)

    # Traffic keeps left: looking east, the eastbound road is on the left (north), its motorcycle lane outside it.
    fast = 80 if s0 >= PB_FAST - 1.0 else 70
    for name, x, back, speed in (("road-eastbound", -PB_ROAD_X, False, fast), ("road-westbound", PB_ROAD_X, True, 70)):
        # The trunk road one way: its lanes stay in the middle of the line; the motorway's keep its reserve and stand 2.5 m off it.
        out += [f"[deck-{name}]", 'network = "road"', 'preset = "core.trunk-road"', f"lanes = [{2 if narrow else 3}, 0]",
                f"lane_width_m = {num(PB_OLD_LANE if narrow else PB_LANE)}",
                f"speed_kmh = {speed}", f"line = {line(x, back)}", ""]
    if old:
        return "\n".join(out)
    # OSM ways 762641599 and 762641598: highway=path, motorcycle=designated, bicycle=no, foot=no, one lane, one way.
    for name, x, back in (("motorcycles-eastbound", -PB_MOTO_X, False), ("motorcycles-westbound", PB_MOTO_X, True)):
        out += [f"[deck-{name}]", 'network = "road"', 'preset = "core.rural-road"', "lanes = [1, 0]", f"lane_width_m = {num(PB_MOTO_W)}",
                'lane_users = ["driving motorcycle"]', f"line = {line(x, back)}", ""]
    return "\n".join(out)


def pb_register(pid, name, piers, osm, what, main=False, old=False):
    s0, s1 = piers[0], piers[-1]
    mid, heading, place = PB_SWEEP.frame(s0, s1)

    def full(m):
        pb_deck(m, pid, place, piers, main, old)
        for s in piers:
            if s in PB_TOWERS:
                pb_pylon(m, pid, place, s)
            else:
                pb_pier(m, place, s, pb_narrow(s, old, main), pb_side(piers, s))
        finish(m, pid)

    lat, lon = origin_at(full, pid, mid[0], mid[1], heading)
    lat, lon = (m + (o - m) / GAME_SCALE for m, o in zip(mid, (lat, lon)))
    sx, sz = SHIFTS[pid]
    EXTRA[pid] = pb_tables(place, piers, main, lambda x, z: (-x - sx + 0.0, z - sz + 0.0), old)
    if old:
        lanes = ("Three lanes each way with a hard shoulder" if main else "Two lanes each way") + ", before the widening of 2009"
    else:
        lanes = "A motorway of three lanes each way, with a lane for motorcycles outside each carriageway"
    landmark(
        pid, name,
        f"A stretch of the Penang Bridge (1985) between Penang Island and the mainland of Malaysia, 8 km of bridge in all (chainage {s0:.0f} "
        f"to {s1:.0f} m from the island): {what}. {lanes}; traffic keeps left. Joins its neighbours end to end.",
        "Penang Bridge", dict(latitude=lat, longitude=lon, heading_deg=heading, osm=osm),
        structure=dict(road_speed_kmh=70, datum="sea"), jobs=0, basement_levels=0, depth_m=10.0)(full)


def pb_all(old=False):
    """The eight pieces of today's bridge, or with old those of the bridge of 1985."""
    end_id, end_name = ("-1985", " (1985)") if old else ("", "")
    west = pb_piers(0.0, PB_MAIN[0], 68)
    east = pb_piers(PB_MAIN[1], PB_FAST, 21)
    curve = pb_piers(PB_FAST, 5400.0, 36)
    far = pb_piers(5400.0, 7400.0, 50)
    end = pb_piers(7400.0, PB_LEN, 15)
    outline, eastern = "way/601267471", "way/706111877"
    span = lambda ps: f"a concrete viaduct of {ps[-1] - ps[0]:.0f} m on piers about {(ps[-1] - ps[0]) / (len(ps) - 1):.0f} m apart"
    pb_register(f"{PB_ID}-west-1{end_id}", "Penang Bridge, island viaduct 1" + end_name, west[:35], "way/336762725", span(west[:35]), old=old)
    pb_register(f"{PB_ID}-west-2{end_id}", "Penang Bridge, island viaduct 2" + end_name, west[34:], "way/336762725",
                span(west[34:]) + ", climbing to the main span", old=old)
    pb_register(f"{PB_ID}-main-1985" if old else PB_ID, "Penang Bridge, main span" + end_name, [PB_MAIN[0], PB_TOWERS[0], PB_TOWERS[1], PB_MAIN[1]], outline,
                "the cable-stayed bridge over the shipping channel, spans of 107.5, 225 and 107.5 m, 33 m above the sea, hung from four "
                "free-standing concrete pylons 101 m high", main=True, old=old)
    pb_register(f"{PB_ID}-east-1{end_id}", "Penang Bridge, mainland viaduct 1" + end_name, east, "way/336762725", span(east) + ", coming down from the main span", old=old)
    pb_register(f"{PB_ID}-east-2{end_id}", "Penang Bridge, mainland viaduct 2" + end_name, curve, eastern, span(curve) + ", with the long bend", old=old)
    pb_register(f"{PB_ID}-east-3{end_id}", "Penang Bridge, mainland viaduct 3" + end_name, far, eastern, span(far), old=old)
    pb_register(f"{PB_ID}-east-4{end_id}", "Penang Bridge, mainland viaduct 4" + end_name, end[:9], eastern, span(end[:9]) + ", turning north-east", old=old)
    pb_register(f"{PB_ID}-east-5{end_id}", "Penang Bridge, mainland viaduct 5" + end_name, end[8:], eastern, span(end[8:]) + ", down to the shore of the mainland", old=old)



pb_all()
pb_all(old=True)

PACK.setdefault("stages", {})[PB_ID] = {"upgrade": 165, "earlier": [{
    "id": PB_ID + "-1985", "name": "Penang Bridge (1985)", "main": PB_ID + "-main-1985",
    "description": "The bridge between Penang Island and the mainland as it opened in 1985: six lanes on the main span and four on the "
                   "viaducts on either side, which were widened in 2009.",
    "pieces": [f"{PB_ID}-{piece}-1985" for piece in ("west-1", "west-2", "main", "east-1", "east-2", "east-3", "east-4", "east-5")],
    "since": "1985-08", "price": 580}]}


# =============================================================================
# Writing
# =============================================================================

def asset_toml(a, lo, hi):
    text = CITY_ASSET_TOML(a, lo, hi, "Tools/assets/" + SCRIPT)
    loc = a["location"]
    lines = [
        "[landmark]",
        "unique = true",
        f"real_name = {quote(a['real_name'])}",
        "",
        "[location]",
        f"latitude = {coord(loc['latitude'])}",
        f"longitude = {coord(loc['longitude'])}",
    ]
    if "heading_deg" in loc:
        lines.append(f"heading_deg = {num(loc['heading_deg'])}")
    if "osm" in loc:
        lines.append(f"osm = {quote(loc['osm'])}")
    lines.append("")
    st = a.get("structure")
    if st:
        lines.append("[structure]")
        for key in ("road_speed_kmh", "road_advisory_speed_kmh", "rail_speed_kmh"):
            if key in st:
                lines.append(f"{key} = {st[key]}")
        if "datum" in st:
            lines.append(f"datum = {quote(st['datum'])}")
        lines.append("")
    pts = LIGHTS.get(a["id"])
    if pts:
        lines.append("[lights]")
        for kind in ("warm", "beacon"):
            of = [p for p in pts if p[0] == kind]
            if of:
                lines.append(f"{kind} = [" + ", ".join(f"[{num(x)}, {num(y)}, {num(z)}]" for _, x, y, z in of) + "]")
        lines.append("")
    return text + "\n" + "\n".join(lines) + "\n" + EXTRA.get(a["id"], "")


def main():
    ap = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    ap.add_argument("--root", default=os.path.join(REPO, "Assets", "StreamingAssets", "Packages"),
                    help="folder the package folder is written into")
    ap.add_argument("--list", action="store_true", help="print each asset's size and triangles")
    args = ap.parse_args()
    out = os.path.join(args.root, PACK_ID)
    # Lights are collected while the models are built: start afresh for each run.
    LIGHTS.clear()
    europe_city.asset_toml = lambda a, lo, hi, script: asset_toml(a, lo, hi)
    try:
        europe_city.write_pack(PACK_ID, PACK, out, args.list)
    finally:
        europe_city.asset_toml = CITY_ASSET_TOML
    manifest = os.path.join(out, "manifest.toml")
    with open(manifest, encoding="utf-8") as f:
        text = f.read().replace("europe_city.py", SCRIPT)
    with open(manifest, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)


if __name__ == "__main__":
    main()
