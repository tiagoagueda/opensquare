# How OpenSquare talks about itself

The one place for the words the project uses about itself: the README, the
website, the press kit, store pages, release notes and posts all take their
text from here, so they say the same thing (issue #854). Change the text here
first, then everywhere else.

Every sentence below must be true of the game as it is. When the code
changes, check the claims; when something is only planned, say "planned" or
leave it out. The website's generator (`site/build.py`) reads the sections
below by their headings: keep the level-2 headings, their order, and the
`###` titles under "Pillars" and "FAQ".

## One-liner

A free, open-source city builder on real places at their true size, where
every household is simulated.

## Elevator pitch

OpenSquare is a city builder you can start anywhere on Earth: pick a place
on the map, and the game makes its ground and water from open data, at
their real size. You lay roads, zone land and run the utilities, services,
transport, budget and politics of a town where every household lives, works
and votes. It is free, under the MIT licence, and in alpha. Mods load the
same way as the game's own content, and the code, the issues and the plans
are all public.

## Description (50 words)

OpenSquare is a free, open-source city builder. Start on any real place,
made at its true size from open map data, or on an invented map. Lay roads,
zone land and run utilities, services, transport and the budget, while every
household is simulated. It is in alpha: rough, but playable.

## Description (150 words)

OpenSquare is a free, open-source city builder. Start on any real place in
the world, made at its true size from open elevation and map data, or on an
invented map up to 200 km a side. Everything has its real size: a 15 m road
takes 15 m of ground.

Lay roads, bridges and tunnels; zone land; bring in power, water and sewers;
run schools, hospitals, fire and police, buses, trams, metros and trains.
Every household is simulated: where its people live and work, how they get
there, what they earn and how they vote. Firms trade, elections are held,
and disasters strike.

Content is data: buildings, vehicles, rules and scenarios come in packages,
and community packages load exactly as the game's own. The code is under the
MIT licence. OpenSquare is in alpha: many systems are first versions, so
expect rough edges, and tell us what you find.

## Description (500 words)

OpenSquare is a free, open-source city builder, developed in the open under
the MIT licence, and in alpha.

**Start anywhere.** A new game can start on a real place: point at it on the
map, draw a rectangle, and the game builds the ground from Copernicus
elevation data and the rivers, lakes and coast from OpenStreetMap. Maps can
be any rectangle up to 200 km a side. An option also brings in today's
streets, buildings and census population. Invented maps are made from a
seed.

**True scale.** A 15 m road takes 15 m of ground, a 100 m tower is 100 m
tall, and roads grade the land beneath them, with embankments and cuttings
that cost money to dig. The original ground is kept, so it can always be
restored.

**A town that lives.** Every household is simulated, down to its people:
their ages, schooling, jobs, savings, rent, homes and the trips they make.
Traffic follows lanes, signals and priority rules; people walk, cycle, drive
or take the bus, tram, metro or train. Firms make and sell goods, hire
workers and trade with the outside world by road, rail, sea and air. The
town needs power, drinking water, sewers, waste collection, schools, health
care, police and fire cover.

**Govern, not just build.** The player is the local government. Building
needs money, a land-use plan that allows it, ground that can carry it and,
for contested projects, the consent of the people affected. Residents form
opinions and vote in local elections, and losing one is not the end: the
game goes on under another mayor. Country rules, such as how elections work
and what needs a vote, are data; the first ones are for Portugal and France.

**Weather and hazards.** Days, nights, seasons and weather affect traffic,
energy and growth. Floods, earthquakes, wildfires, storms and more can be
left off, set to happen at a chosen rate, or started by hand.

**Play together.** Several players can share one city in different roles,
such as mayor, treasurer and transport manager, or each govern a neighbouring
municipality. Games run with no server, over a local network, a forwarded
port or a VPN, and every machine runs the same simulation. Multiplayer is
the newest part of the game and the least tested.

**Open to change.** Buildings, vehicles, roads, rules, scenarios and Lua
plugins all come as packages, and a community package loads exactly as the
game's own content. The game is translated on Weblate, and anyone can add a
language there.

**For every region.** The game is meant for cities everywhere. Landmark
packs already cover every inhabited continent; the first building, vehicle and rule
packs draw on the places the project knows best, and packs for more regions
are planned and open to contributors.

**Alpha.** Many systems are first versions. Expect rough edges, missing art
and bugs, and saves that may not carry over to later versions. The first
builds are for Windows (zip) and Linux (tar.gz); macOS is not yet available.

OpenSquare is not affiliated with Cities: Skylines or any other city-building
game.

## Pillars

### Real places at true scale

Start on any place on Earth, made from open elevation and map data, or on an
invented map up to 200 km a side. Everything has its real size, from a 15 m
road to a 100 m tower, and the ground under a city is the real ground.

### Every household simulated

One agent per household, with every person in it counted. People live, work,
shop, travel and vote; firms trade; the town needs power, water, services
and transport, and its government needs money, a plan and consent to build.
The simulation is deterministic: bugs can be replayed, and every player's
machine runs the same city.

### Free and open source

The game is free, and its code is under the MIT licence. The code, the
issues, the roadmap and the design decisions are public, and anyone can
take part.

### Mods count as much as the core

The game's own buildings, vehicles, rules and scenarios are packages, and a
community package loads exactly as they do. Lua plugins add rules, tools and
panels; signed C# plugins run only when the player allows them.

### Play together

Several players can share one city in different roles, or govern
neighbouring towns, with no server needed. Multiplayer is the newest part of
the game and is still being tested.

## Audiences

- **City-builder players.** A city builder that starts on a real place at
  its true size and simulates every household. Free to download; in alpha,
  so expect rough edges, and your reports shape what comes next.
- **People who mod city builders.** Every building, vehicle, rule and
  scenario is a package, and yours load exactly as the game's own. Lua for
  rules and tools, a separate asset editor, packages from git or a
  repository. The format is documented and in the open.
- **The open-source and Linux crowd.** MIT licence, developed in the open,
  with public issues and plans; built on open data (OpenStreetMap,
  Copernicus). Linux builds are published beside the Windows ones.
- **Simulation and urbanism fans.** Real ground and real water, land-use
  plans, consent for contested projects, local elections, public transport
  from real timetables, and households that choose where to live and how to
  travel. Each system's model is written down in the repository's docs.
- **Contributors.** Code, art, sound, maps and scenarios are welcome. Issues
  marked "good first issue" are a place to start, and CONTRIBUTING.md says
  how the project works.
- **Translators.** The game is translated on Weblate, in the browser. Any
  language can be added, and new text reaches Weblate by itself.

## FAQ

### Is this Cities: Skylines?

No. OpenSquare is an independent open-source game in the same genre. It is
not affiliated with, endorsed by or sponsored by Colossal Order, Paradox
Interactive or the Cities: Skylines series, and it uses no code, art,
interface or text from it or from any other game.

### Why open source?

So that anyone can read how the city works, fix what is wrong, add what is
missing, and keep the game alive whatever happens to the project. Content is
data, so a mod can change almost anything without a fork.

### Who makes it, and how?

The game is built by its maintainer with AI coding assistance (Claude). The
design and every decision are the maintainer's: what the game is, how each
system should work, and what goes in. The AI helps write and test the code,
and all of it is open to read in the repository, with each change and its
reason in the history and the issues. Contributions are welcome, through
issues and pull requests, under the rules in CONTRIBUTING.md.

### Is it finished?

No. It is in alpha: you can play a city from the first road to a growing
town, but many systems are first versions, the art is rough in places, and
saves may not carry over to later versions. Reports from players decide what
is fixed first.

### Which systems does it run on?

Windows (64-bit) and Linux (64-bit, tar.gz) for the first alpha. macOS is
not yet available.

### Where does donated money go?

To the project's maintainer, who pays the project's costs from it: the
servers (code, reports, website), the Weblate server for translations, store
fees later, and time to work on the game. Buy Me a Coffee and the Bitcoin
network take their own fees. The game is free and stays free either way;
there are no ads, nothing to buy, and nothing behind a donation. Thank you to
everyone who gives.

### How can I help without coding?

Play it and report what goes wrong or feels wrong. Translate it on Weblate.
Make buildings, vehicles, maps or scenarios as packages. Tell someone who
likes city builders about it. And if you can, donate.

## Voice

- **The project speaks, never a person.** "OpenSquare does…", "the project
  plans…", "we" for the project at most. No faces, no personal stories, no
  names beyond "the maintainer", no personal contact details.
- **Plain words, short sentences, British English** ("colour", "licence" as
  a noun, "neighbour"). Name things as the player sees them in the game, not
  as the code calls them.
- **Honest about alpha.** Say what works today. Say "planned" for anything
  that is not in the game yet, or leave it out. Never promise dates.
- **No hype.** Not: revolutionary, ultimate, next-generation, stunning,
  epic, massive, game-changing, the best, a Cities: Skylines killer. Show a
  picture or a number instead.
- **Universal.** The game is for every region. The first European content
  is what the project knows best, not who the game is for: never call it a
  European city builder.
- **Pictures first.** The game's interface is visual with little text, and
  posts follow it: a screenshot or a clip, then one or two lines.
- **The name** is OpenSquare: one word, capital O and S. Lower case
  (`opensquare`) only in addresses and handles.
- **Every public page** carries the not-affiliated notice (below).
- **Videos with the game's sound** carry the credits of what is heard. The
  three tracks with an author's name are CC BY 3.0: "Local Forecast (Slower)",
  "Easy Lemon" and "Airport Lounge" by Kevin MacLeod (incompetech.com),
  licensed under Creative Commons: By Attribution 3.0
  (https://creativecommons.org/licenses/by/3.0/). The other three are CC0 and
  need none. Two background recordings need a credit too where they are heard:
  the morning birds ("Dawn chorus at Glencairnie big bungalow Craigmore" by
  DivyaCM, CC BY 4.0) and the night insects ("Nature sounds ambience in a
  Dordogne pond" by Glaneur de sons, CC BY 3.0), both cut into loops and
  levelled. Links: `Assets/ThirdParty/CREDITS.md`.

## Not-affiliated notice

Use this text, unchanged, wherever the game is presented:

> OpenSquare is an independent open-source project. It is not affiliated
> with, endorsed by or sponsored by Colossal Order, Paradox Interactive or
> the Cities: Skylines series, or any other city-building game. All
> trademarks belong to their owners.

## Facts

| | |
| --- | --- |
| Name | OpenSquare |
| Genre | City builder |
| Status | Alpha |
| Price | Free |
| Licence | MIT (code); third-party content under its own licences |
| Platforms | Windows (64-bit) and Linux (64-bit); macOS not yet |
| Engine | Unity 6, with DOTS for the simulation |
| Languages | English; more on Weblate (Portuguese so far) |
| Multiplayer | Yes, no server needed; early |
| Maps | Real places from Copernicus and OpenStreetMap, or invented; up to 200 km a side |

## Links

- Code, issues and plans: https://source.tiagoagueda.com/tiagoagueda/opensquare
- Read-only mirror and downloads: https://github.com/tiagoagueda/opensquare
- Latest release: https://github.com/tiagoagueda/opensquare/releases/latest
- Translations: https://translate.tiagoagueda.com/projects/opensquare/
- Support: [FUNDING.md](../FUNDING.md)
- Press contact: `CONTACT_ADDRESS`
