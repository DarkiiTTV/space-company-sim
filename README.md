# Space Company Simulator

A single-player PC game about running a private space company: design rockets, bid against rival
companies for contracts from real countries and companies, launch your own constellations and research
programs, all on a realistic 3D globe.

- Design checklist and decisions: [design doc](https://claude.ai/artifact/4Df24z2a5B7bm6iELX9yXd)
- Engine: Unity 6 (6.7 LTS) with [Cesium for Unity](https://cesium.com/learn/unity/) for the globe
- Status: **globe prototype**

## What the prototype does

- Start menu: found your company with a name, a company type, a logo and headquarters you place by
  clicking the globe; pick your starting money. The HQ shows on the globe with your logo
- **Company types**: launch provider, satellite manufacturer, satellite operator, Earth observation,
  propulsion company, space tourism, in-space services or ground station network. Each starts with its own
  science-tree knowledge, a strength (cheaper launches, cheaper satellites, more income, cheaper engines, ticket
  deposits, cheaper servicers, busier antennas), starting kit and research team. The last three are modern
  businesses: they can't be picked for a 1961 start
- **Space tourism** (company type): starts with a suborbital capsule, a launch pad near headquarters and the Wayfarer,
  a small single-stage hopper (three Pip engines, a six-seat capsule past 100 km). Three test flights human-rate it;
  people sign up from day one and pay a 10% deposit when they do (refunded if they give up, all refunded after an
  accident), the rest when they fly. Tickets sell 50% better and crewed flights cost 25% less to run. Research booster
  landing to fly the hopper again, and the orbital crew capsule for trips to orbit and station visits
- **In-space services** (Servicing in the top bar, for companies that know autonomous docking): build servicers in
  your satellite factory (or buy them from a maker for 30% more), launch them on your own or a hired rocket from the
  Launch planner, and send them after jobs. Debris removers (450 kg, 3 captures) bring down dead stages and satellites
  for space agencies and tow away operators' dead satellites; refuelling tankers (1.2 t, 6 refuels, needs orbital
  refuelling) top up satellites' tanks; life-extension vehicles (2.3 t, geostationary, 3 clients over 15 years) dock with
  old geostationary satellites and are paid monthly for five years each. A low-orbit servicer only reaches targets within
  3 degrees of the plane it was launched into, so the Launch planner aims it at a job's orbit and lists open jobs by
  plane. Captures go wrong 6% of the time (half with on-orbit servicing): the servicer burns propellant and the client
  walks away. Jobs come from 2019 on, about one and a half a month, more each year; ones nobody takes go to rivals that
  know on-orbit servicing. The in-space services type starts with a debris remover built and a debris job waiting
- **Ground stations** (Ground in the top bar, for companies that know ground stations): build stations at 21 real
  places from Svalbard and Troll in Antarctica to Singapore, add antennas (up to 12 each), and rent passes to the
  world's satellites. Satellites are grouped by orbit (polar and sun-synchronous, inclined around 50 degrees,
  low-inclination, geostationary); each site sees each group as well as its latitude allows, so the Arctic catches
  most of the market. You set the price of a pass (about $400 going rate); sales depend on price, reputation and other
  networks' antennas, and are capped by what your antennas can fly. About 2,500 satellites rent ground time in 2027,
  growing 7% a year, faster than other networks add antennas; the game's own operators' fleets count too. The ground
  station type starts with two stations (one near home, one in the far north) and fits 20% more passes on each antenna.
  Stations show on the globe; free sites show too while the Ground panel is open
- **Logo maker**: badge (5 shapes, 13 symbols including your initials as a monogram, colours, inner ring)
  plus the name in your choice of lettering (geometric, bold, light, slanted, wide, outline), letter
  spacing, accent (underline, swoosh, orbit) and colour, laid out beside or under the badge, or name only.
  The lettering is a stroke font drawn for this game
- **Research**: a science tree of 75 technologies in 6 branches (propulsion, structures and reuse, guidance and
  operations, satellites, payloads, human flight) over 4 eras. Science comes from your research team each month
  and from every launch; a project costs science up front and takes months. The team runs one project at a
  time; project wings in the research lab let it run more side by side, and test labs shorten a field's
  projects. What you know decides which engines you can use, how many stages you can stack, tank mass and
  cost, engine cost and efficiency (staged combustion, full-flow), structure mass, assembly and launch
  operations cost, ascent losses, how often rockets fail, satellite sizes, types, cost and lifespan, imaging
  income, network capacity, support and dish costs, and which programme work you can bid for. The
  fourth era, Interplanetary, holds Mars landing, nuclear thermal propulsion, inflatable habitats,
  solar-electric tugs, deep-space optical links, a Mars propellant plant and artificial gravity. Every node now does
  something: no placeholders are left. The screen shows branch colours, an
  expertise bar on every known node, a side panel with what a node needs, what it leads to and the programme
  work it opens, and filters for "ready to research" and "known"
- **Expertise**: what you know gets better with use. Each technology's effect grows from what its card says to a
  quarter more over ten years (tanks 30% cheaper become 37.5% cheaper, a phased array's 35% more capacity
  becomes 44%, and its extra cost shrinks). Every month counts; your own launches, the satellites you fly and
  programme work count extra for the technologies they use. Real companies start with their know-how mastered.
  Satellites keep the performance they were built with
- **Programmes**: big multi-year work from space agencies, on a schedule: International Space Station services
  (day one: cargo launches, cargo ships, crew transport, science racks), the Lunar Gateway (year 2), a commercial
  space station (year 2), orbital debris clean-up and a great observatory (year 3), more rounds of station
  services every three years, an Artemis Moon base (year 4: cargo landers, a surface habitat, a lunar relay, an
  oxygen plant, heavy launches), a planetary defence mission, an orbital hotel, Mars sample return, an orbital fuel
  depot, an orbital factory and a space solar power demonstrator (years 5 to 7), then a Mars base (year 9: nuclear
  transport stage, landers, habitat, propellant plant, relays, heavy launches), a lunar settlement and a rotating
  station with artificial gravity (year 12). Some wait for another to get going: the Mars base and lunar
  settlement are announced only once bidding on the Moon base is over, and the Programmes screen shows what each
  is waiting for. Rivals pick up new know-how over the years so the late programmes find bidders. Each programme is split
  into lots that need certain technologies; bids stay open five months, and the agency picks one to three
  companies per lot on price and reputation, each getting the whole lot at its own price. Development lots pay
  monthly for years (the work costs about two thirds of the budget, less as you master it, and stops while you
  have no working factory); launch lots become a run of launch contracts with the advances paid on signing. A
  lot nobody can do is asked for again a year later, twice, then dropped. Rivals (at most four development lots
  and three launch lots each) bid with their own know-how (SpaceX, Blue Origin,
  Firefly, Novaform and others), and buying a company brings its programme work. Budgets are rough game
  estimates
- **Launch reliability**: every launch can fail. A new design fails about one time in ten; each flight of it
  makes the next safer, down to a tenth of that after about twelve flights. More stages and engines add risk;
  a quality assurance lab, a flight dynamics team and some research cut it. Real companies' rockets start
  with their flight record. A failure loses the rocket and its payload (shown on the globe where it happens),
  earns half the science, wears the pad more and costs reputation; a client's payload also pays nothing
  more than its advance. The Hangar and the Launch planner show the chance of reaching orbit
- **Reusable rockets**: research booster landing legs and autonomous landing, then switch on "Land the first stage"
  for a design in the Hangar. The booster keeps a little propellant for the landing and carries legs and fins, so
  the rocket lifts roughly 15-25% less (a recovered Falcon 9 lifts about its published 17.5 t to low orbit). Each
  booster gets a serial number (B1, B2...) and flies again for a tenth of its cost plus the recovery (a ship for a
  big booster, a flight back to the pad for a small one); rapid reuse halves refurbishment again and stretches a
  booster's life from 15 to 40 flights. Landings go wrong often at first and get safer with every one; a booster
  lost on landing, or with a failing first stage, is gone. The Hangar lists the boosters ready to fly, the Launch
  planner says which one flies next, and a message tells you when it lands. SpaceX starts with its real fleet and
  hundreds of landings behind it, Blue Origin with New Glenn's first landed booster
- **Crewed flights** (Crew in the top bar): sell seats on suborbital hops (6 seats, past 100 km and back, about
  $750,000 a seat), three-day trips to orbit (4 seats, about $55M) and two-week station visits (4 seats, about
  $70M, with docking). Set the ticket prices; people sign up each month, more when tickets are cheaper, your
  reputation higher and your record clean, and rivals flying the same trips (SpaceX, Blue Origin) take part of
  the market. Pick a crewed flight as the payload in the Launch planner: a hop flies straight up and back down on
  the globe, an orbital capsule circles until its crew comes home. Crews fly only on your own human-rated rockets
  (three flights of the design and under 4% failure chance; uncrewed test flights of the capsule count). If the
  rocket fails, the launch escape system saves the crew nine times in ten; if not, the crew is lost, you are
  grounded for a year, the waiting lists empty and your reputation crashes. A small single-stage hopper that lands
  itself makes suborbital hops pay. Prices follow today's tickets; demand numbers are game estimates
- **Cash warnings**: the top bar shows how many months your cash lasts while you lose money (amber under a year),
  and each quarter's report warns you in time to borrow or sell shares in Finances. Growing businesses get cheaper
  to run as they grow, so Firefly's losses close over a few years; Isar starts with its June 2026 Series D money
  but needs investors within about two years. Programme agencies weigh price more against reputation, and
  experience with a lot's technologies helps, so a newcomer can win station work at about three quarters of the
  budget; the Programmes screen estimates what bid would win
- **Hired launches**: companies without their own rockets buy rides on three fictional launchers
- Or run a real company: SpaceX (Falcon 9), Rocket Lab (Electron), Blue Origin (New Glenn), Firefly
  Aerospace (Alpha) or Isar Aerospace (Spectrum), each with its real headquarters, launch sites and
  engines. They start as pure launch providers, with no satellite know-how or satellites of their own.
  Logos are generic stand-ins and the money figures are rough game estimates, not real financial data
- **Market**: clients (fictional companies, and governments, defence ministries and universities of real
  countries) post three kinds of contract. **Satellite builds**: a manufacturer with a satellite factory and
  the right know-how builds the client's satellite (paying the build cost up front) and is paid on delivery;
  a factory out of service delays production. **Services**: an operator sells connectivity or imagery from its
  own satellites in orbit for 12 to 36 months, paid monthly (each satellite serves one client plus three per
  tonne). Each running service adds a little reputation every month, and services don't use mission control
  slots. **Launches**: launch contracts with a payload, target orbit, budget and deadline. You and the rival
  launch companies bid; clients pick on price and reputation. The winner gets 20% on signing and the rest
  after launch, and pays a 30% penalty for missing the deadline. Fly a won contract from the Launch planner
  (the client's satellite goes up on your rocket; you pay only for the rocket). The Rivals tab shows each
  company's offer, launches this year, contracts won, contracts in hand and reputation. Rivals are the real
  companies you didn't pick plus fictional launchers, satellite builders and operators; their prices and rates
  are game estimates. Mission control limits how many contracts you take on at once (3, plus 3 for each console row). Your reputation shows
  in the top bar, next to this quarter's net earnings (green or red); from 60, clients also offer long-term deals (3 to 12 launches, one every few months) that you
  accept or decline without bidding. A deal takes one mission control slot
- **Satellite designer** (Hangar, Satellites tab): design communications and imaging satellites like rockets. Pick the
  mass and a part for each slot: antennas (fixed beams, phased arrays, multibeam V-band) or camera (medium resolution,
  high-resolution optics, radar), power (body-mounted cells, deployable arrays, triple-junction arrays), propulsion
  (none, cold gas, Hall thrusters, ion engines: 5 to 15 years in service), electronics (standard, or radiation-hardened
  for full life in medium orbit), links (ground gateways or laser links) and processing (transparent or on-board
  digital). Parts multiply capacity, coverage (how low in the sky dishes work), connection quality, lifespan, imaging
  income and cost. Better parts come from the science tree (Satellites and the new Payloads branch). Satellites keep the
  parts they were built with; satellites from older saves count as standard. The Launch planner flies your designs and,
  for communications satellites, shows how the coverage of each region you sell in changes with the launch
- **Satellite production** (satellite designer, Build and buy tab): satellites have to be built before they fly. Your
  satellite factory has production lines (one, plus one per clean room), shared with client builds, which go first.
  Each satellite takes months on a line (about 2 for 150 kg, 3.5 for a tonne); repeats of an order take half as long, less in
  big orders and with a series production line. Or buy from a satellite maker (Kettleby, Novaform, Lindqvist), who charges about
  30% over list and delivers in a few months; without a factory that's the only way. You pay when you order, finished
  satellites wait in storage (on the balance sheet as "satellites built or on order"), and a launch costs only the
  rocket. The tab shows your price against the cheapest maker's and what you save, with each discount listed (company
  type, factory modules, research). A design with satellites built or on order is locked: copy it to change it. The
  Launch planner shows how many are ready and only flies those
- **Network**: run your own connectivity business from your communications satellites. Twelve regions (North
  America, Europe, Africa, South Asia, the Arctic, ships and aircraft on the oceans and more) each have their own
  number of possible customers, usual price, growth, licence and gateway costs. Buy a region's licence, set your
  broadband price per region and one IoT price, and customers choose between you, rival networks and doing
  without, by coverage, congestion, delay, price and reputation. Coverage comes from your orbits: the
  inclination decides how far north and south a shell reaches, more satellites fill the gaps, low orbits answer
  fast but see a small patch, medium orbits (up to 20,000 km) see far but are slower. Capacity grows with
  satellite mass and number and is shared over the regions a shell passes. Customers need a dish (a cost to you)
  and support each month; capacity nobody uses is sold wholesale. A good network builds reputation each month and
  at 10,000, 100,000, a million and ten million customers; a patchy or congested one costs it, and closing a
  region with customers costs more. Rivals: SpaceX (a huge low-orbit network that keeps growing) and Skyweave
  (geostationary, sells IoT); their prices react each quarter. Buying a rival with a network takes its
  satellites, customers and licences. Customer numbers and prices are game estimates
- **Companies**: every company in the game (the rivals, two more that don't bid for contracts: an engine maker
  and a ground-station network, and you) with its market value, revenue and earnings over the last year, P/E,
  R&D as a share of revenue and revenue growth. Each company keeps real books: its business lines, the contracts
  it wins and flies, R&D it raises when money is good and cuts when it runs low, and new shares sold before it
  runs dry. Market value is net worth plus what investors pay for revenue, brand and technology, times
  investors' mood: the mood rises with revenue growth and R&D spending, and drops the moment R&D is cut (yours
  too: set your R&D budget in Research). A company's existing business grows faster with more R&D and stalls
  without it. Pick a company to see what it owns, then buy it for its market value plus a 30% takeover premium,
  in cash: its cash, assets, loans and business lines join your books, its R&D joins your budget, its pads and
  buildings join yours (modules up to each module's limit), you learn what it knew and get its rockets (with
  their flight record and engines), its satellites in orbit and its contracts in hand (clients allow two extra
  months), and your reputation moves halfway to its own if that's higher
- **Supply chain**: companies pay each other. Satellite operators order satellites for themselves: Brightwater
  buys batches of 2 to 4 imaging satellites, Skyweave batches of 8 to 16 small satellites for a new low-orbit
  IoT network. The order goes on the Market board (marked "company in the market"), satellite makers and you bid,
  and the operator pays the advance and the rest from its own cash. Once built, it posts a launch for them, sized
  to what launch companies charge (posted again with more money if nobody bids). In orbit they join its fleet or
  network and its books. A launch you hire pays the company that flies it. Kestrel and Meridian buy their
  engines from Corvane Propulsion on every flight, and any company can buy Corvane's Kite, Osprey and Lantern
  engines without research, at list price, paying Corvane for each one flown. Buy Corvane and you build them for
  60% of list, and Kestrel's and Meridian's engine payments come to you. A company's detail card shows who it
  buys from and sells to
- **Sky**: behind the globe, the 9,096 real stars you can see with the naked eye (plus a faint field of smaller
  ones), the Milky Way and the Magellanic Clouds, the Sun, the Moon with its real phase and the five bright
  planets where they really are on the game date. Hover a planet, the Moon or a bright star to see its name.
  A blue haze of atmosphere glows round the Earth's edge, warm at sunrise and sunset, and the Sun's glare
  spills over the edge as it comes out from behind the Earth. The sky turns with the game clock but never
  faster than a calm 2 degrees a second, so it doesn't whirl at high game speeds.
- **Music**: calm space music made as you play (slow pad chords, a low drone, sparse bells with echoes, a long
  reverb), so it never repeats. The Music button in the top bar sets it off, quiet, medium or loud and skips
  to the next piece; the title screen has an on/off switch. The setting is remembered.
- **Facilities**: launch pads at launch sites grow in 3 levels: your own rockets need a pad at the site, and
  bigger pads take heavier rockets and turn around faster. The rocket factory, satellite factory, research lab
  and mission control at headquarters are modular: build the main building, then add modules one at a time,
  each with its own price, build time and upkeep. Rocket factory: tank welding line, engine machine shop,
  integration bays, quality assurance lab, composites shop. Satellite factory: clean rooms (more client builds
  at once), thermal-vacuum chamber, antenna test range, series production line. Research lab: computing
  clusters, project wings, engine test stand, materials lab, simulation centre, payload lab. Mission control:
  console rows (more contracts at once), launch control suite (faster pad turnaround), flight dynamics team,
  sales office (better bids, more long-term offers). Every building wears out (pads also with each launch):
  below 60% its modules work at half strength, below 30% it stops until repaired. Switch maintenance off to
  save upkeep at the cost of faster wear. Games saved before modules get the modules of their old level
- **Save and load**: the Save button in the top bar saves the game under a name and lists your saves to load
  or delete; the title screen has Continue (newest save) and Load game. The game also saves itself to
  Autosave every game month (at most every two minutes). Saves are plain JSON files in the player data folder (on
  Windows, `%USERPROFILE%\AppData\LocalLow\<company>\<product>\Saves`)
- **Finances**: cash, debt, net worth, valuation, credit rating and your ownership stake; quarterly
  revenue and costs chart, monthly cash and net worth chart, quarterly reports (income and cash flow),
  balance sheet with depreciating assets, loans from lenders (rate depends on your rating, repay early
  any time) and investor offers that trade shares for cash
- Country borders drawn on the globe (toggle in the status bar), your home country outlined, and the
  country under the cursor shown at the bottom
- Real 3D Earth with terrain and satellite imagery streamed from Cesium ion
- Day and night lighting from the Sun's real position for the game date
- Game clock with pause and four speeds: an hour, 12 hours, a day or a week of game time per second. Time slows
  down automatically while you watch a launch climb (press a speed button to skip)
- 13 real spaceport locations you can select; each shows Earth's rotation bonus, the lowest
  inclination it can reach, and how much the starter rocket can carry to low orbit and sun-synchronous orbit
- 4 demo satellites on real Keplerian orbits, with orbit lines and ground tracks
- **Hangar**: design rockets from stages, choosing engines (7 original models across kerosene, methane and
  hydrogen that you research, 5 you can buy from Corvane, plus your real company's own engines), engine counts and propellant; delta-v,
  thrust-to-weight, cost and payload update live
- **Launch planner**: pick a site, rocket, target orbit (altitude up to 20,000 km and inclination, with presets for
  lowest, 51.6°, polar and sun-synchronous, 400 to 8,000 km) and payload, and up to 60 satellites per flight
  (built together, each costs less); higher orbits need more delta-v (a climb to 250 km, then a transfer); see whether it reaches orbit, then pay and launch.
  The climb is animated and the payload joins your satellites in the right orbit over the launch site
- Every launch pays for the rocket and the payload it carries (test mass, communications or Earth
  imaging satellite). Imaging satellites earn a monthly income (60% without your own ground stations);
  communications satellites earn through your Network. Satellites lose book value over 10 years
- Interface built with UI Toolkit: sharp text at any resolution, a top bar with your logo, the date, a
  game speed control, cash and icon buttons for every panel (with a count of contracts to fly on Market and
  research progress under Research), cards that only appear for what you select, and lists you open when
  you need them (Sites, Satellites). The icons are drawn for this game
- Orbit and rocket maths in a separate, engine-free C# library with unit tests
- **World events** (Market, World news tab): governments cut their space budgets (fewer, smaller contracts from that
  country for a year or two) or start a space race (more, richer ones); a rocket that fails may be grounded for a few
  months while investigators work (yours or a rival's: grounded rivals don't bid and their hired rockets can't fly);
  a flaw in an engine maker's engines grounds every rocket flying them; solar storms knock out a share of satellites
  (radiation-hardened ones lose a quarter as many, medium orbits more); investors swing between boom and slump
  (every company's value moves); and parts shortages make rockets and satellites dearer. Each event pops up as an
  alert, and the tab lists what's happening now, its effect and when it ends, and what happened before. Events are
  saved
- **Key staff** (Staff button in the top bar): hire named, fictional people into nine posts. Six engineering leads
  each speed up their branch of research by up to 25% and bring a strength (propulsion and guidance: rarer launch
  failures; structures: cheaper rockets; satellites: cheaper satellites built faster; payloads: more imaging income
  and network capacity; human flight: crews survive failed launches more often). A chief operating officer cuts
  facility upkeep, a finance chief gets cheaper loans and a better valuation, and a head of sales wins bids as if your
  reputation were higher and sells more crew seats. Up to six astronauts: orbital trips and station visits need one in
  command, who gains skill with each flight (and is lost with the crew). Hiring costs two months' salary; letting
  someone go costs three. Skill grows every month (twice as fast while their branch is being researched), and so does
  what others would pay: staff paid under 85% of their worth ask for a raise and, a few months later, may leave for a
  rival. A new list of candidates every quarter. Real-company starts come with a full team; a new start-up with one
  lead
- **The space race (1961 start)**: pick the era on the new-company screen. The game starts in January 1961 with
  fictional 1960s companies (Hartwell and Calloway rockets from Florida and California, Ashby's light rocket from
  Wallops Island, Brennan and Ashdown satellites, Atlantic Relay, Corvane engines), their rockets on sale to hire,
  and launch sites that open as they did historically (Kourou in 1968, and so on). Technology arrives with history:
  a node can only be researched once its year has come (methane engines from 2005, landing legs from 2015;
  everything by 2027). Real history happens as news (the first cosmonaut, the Moon pledge, the landing, the oil crisis,
  the dot-com boom and bust, 2008), moving budgets and markets. Agencies run historical programmes (weather and navy
  navigation satellites, the lunar landing, a global relay network, planetary probes, an orbital workshop, a large
  telescope, a navigation constellation, a permanent station, ISS assembly, commercial cargo and crew), and the
  modern programmes start on schedule in 2027. Early satellites are smaller, there's no satellite internet to sell
  until the 1990s (it grows to today's demand by 2027), and no space tourists before 2001. Money is in today's
  dollars. Real companies can only be run in the modern day

## Open it in Unity

You need [Unity Hub](https://unity.com/download), the **Unity 6.7 LTS** editor (Windows build support),
and a free [Cesium ion](https://ion.cesium.com/signup) account.

1. Clone this repository (GitHub Desktop works fine).
2. In Unity Hub: **Add > Add project from disk**, and pick the cloned folder. If Hub asks which editor
   version to use, choose Unity 6.7 LTS.
3. Open the project. The first import downloads packages and takes a few minutes.
   - If Unity asks to enable the new Input System backends and restart, click **Yes**.
4. When the **Space Company setup** dialog appears, click **Set up**. It installs the Universal Render
   Pipeline, recompiles, and builds `Assets/SpaceCompany/Scenes/Globe.unity`.
   You can rerun this any time from the **Space Company** menu.
5. Connect Cesium ion when asked (or **Cesium > Cesium**): click **Connect to Cesium ion**, sign in, then
   **Token > Create New Project Default Token**.
6. Open the Globe scene and press **Play**.

After the first open, commit the `.meta` files and settings Unity generates (`Assets/**/*.meta`,
`ProjectSettings/`, `Packages/packages-lock.json`).

## Controls

| Action | Input |
| --- | --- |
| Move over the globe | Drag with left or right mouse, or WASD / arrow keys |
| Zoom | Mouse wheel, or Q / E |
| Pause | Space |
| Game speed slower / faster | `,` / `.` (or `[` / `]`) |
| Select a site or satellite | Click its dot, or open Sites / Satellites in the top bar |
| Close a panel, then the lists, then the selection | Esc |

## Project layout

| Path | What it holds |
| --- | --- |
| `Assets/SpaceCompany/Core` | Engine-free simulation: WGS84 geodesy, Kepler orbits, ground tracks, Sun position, game clock, rocket equation, engine catalog, rocket blueprints, launch delta-v budget and launch planner, company, company types and finances, science tree and research, buildings, contracts and rival companies, save files, logo rendering and lettering, interface icons, launch sites, star catalogue and planet positions, sky pictures, generated music |
| `Assets/SpaceCompany/Runtime` | Unity scripts: globe camera, markers, orbit lines, ascent animation, Sun light, sky and atmosphere glow, music player |
| `Assets/SpaceCompany/Runtime/UI` | The interface (UI Toolkit, built in code): start menu, top bar, site and satellite cards, lists, Hangar, Launch planner, Finances, Research, Market, Programmes, Crew, Companies, Facilities, Save and load, Music, marker labels |
| `Assets/SpaceCompany/Resources/SpaceCompanyUI` | Interface style sheet (`SpaceCompany.uss`) and runtime theme |
| `Assets/SpaceCompany/Editor` | One-click project and scene setup (Space Company menu) |
| `Sim.Tests` | NUnit tests for the Core library, run with plain .NET |

The simulation uses double precision throughout and only converts to Unity's float coordinates for
display, so orbits stay accurate at planetary distances.

## Run the core tests

```
dotnet test Sim.Tests/Sim.Tests.csproj
```

These also run on every push through GitHub Actions.

## Notes

- Launch site coordinates are approximate; land costs, the starter rocket and the 1,700 m/s ascent-loss
  allowance are gameplay placeholders.
- Real engines use approximate public thrust and Isp figures; unpublished masses and all costs are
  estimates. Real rockets are tuned so their payload to a 300 km orbit lands near the published figure
  (with the booster landed for Falcon 9 and New Glenn). Real-company finances are rough estimates from late-2026 public reporting.
- The globe uses Cesium World Terrain (ion asset 1) with Bing Maps Aerial imagery (ion asset 2).
- Country shapes, land borders and cities come from [Natural Earth](https://www.naturalearthdata.com)
  (public domain), packed into `Assets/SpaceCompany/Resources/SpaceCompanyData` by
  `Tools/pack_natural_earth.py`.
- Stars come from the Yale Bright Star Catalogue, 5th revised edition (Hoffleit and Warren, 1991), via the
  JSON conversion at github.com/brettonw/YaleBrightStarCatalog (MIT), packed by `Tools/pack_stars.py`.
  Planet positions use JPL's approximate Keplerian elements (E. M. Standish); the Moon uses the
  Astronomical Almanac's low-precision formulae. The Milky Way, Moon face, faint stars and music are
  generated in code.
- If text looks pixelated in the editor's Game view (common with Windows display scaling such as 150%),
  open the Game view's aspect menu (top left, e.g. "Free Aspect"), untick **Low Resolution Aspect Ratios**,
  and drag the **Scale** slider back to 1x. Built players always render at full resolution.
