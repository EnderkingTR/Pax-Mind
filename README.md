# Pax Mind

A 2D grand strategy game set in the present-day world, on real borders. It is about politics, not conquest. Leaders have to keep the groups that hold them in power on their side, and they have to manage a society split by age, education, settlement and identity. Computer-controlled countries are meant to act like real leaders: they bargain before they fight, and they weigh what a decision costs them at home.

"Pax Mind" is a working title. The game is in early development; there is no release and no store page.

Türkçe özet [aşağıda](#türkçe).

![Turkey selected, public opinion tab open, two policies in force](docs/images/opinion.png)

## Design

- **Politics before war.** Domestic politics, information and influence come first. Armies come later and stay abstract.
- **The AI is built on models, not scripts.** The models are:
  - Selectorate theory: every ruler depends on a winning coalition.
  - Fearon's bargaining model: war happens when information is uncertain, a promise cannot be trusted, or a stake cannot be divided.
  - Coalition contracts.
  - Memory and perception.

  The game contains no language model.
- **Same rules for everyone.** AI countries face the same society, opinion and elite pressures as the player. They get no bonuses and no exceptions.
- **Everything is explained.** Every effect on public opinion is stored with its cause. The interface can always answer "why did approval among the young fall?"
- **No living leaders.** Leaders and parties are fictional. Leaders' names are drawn when a game starts; parties are described by their politics.
- **Easy to learn, hard to master.** Few systems, deep interaction. Every term in the interface explains itself on hover.

The full design document is in Turkish: [docs/TASARIM.md](docs/TASARIM.md). The rules for disputed territories are in [docs/TARTISMALI_BOLGELER.md](docs/TARTISMALI_BOLGELER.md).

## Prototype scope

The first map covers 32 playable countries in the Balkans, the Middle East, Egypt and Moldova, from Slovenia to Yemen. It includes de facto states such as Northern Cyprus, Transnistria and the Sanaa government.
- The scenario starts on 1 January 2027.
- The map shows who actually controls each area.
- Claims are kept in a separate layer, and occupation does not change ownership.

The United States, Russia, the EU and China act from off the map.

## What works now

| Part | State |
|---|---|
| Map | 528 playable provinces from open boundary data. Occupation and power centres are shown. |
| Society | Every country's adults are split into cells by age × education × settlement × identity, up to 96 cells per country. Population comes from UN, World Bank and GHSL data. Starting views are hand-written: ideology on three axes, trust, activism, media habits and priorities. |
| Political structure | Each country has regime settings, and the regime's label is derived from them. Seven kinds of elite each have a power and a loyalty. Each country has a fictional leader. Five countries have government and opposition blocs. |
| Public opinion | Updated weekly. Approval, trust and vote intention move slowly towards their targets. Policies act through modifiers that record their source, and the interface lists the reasons. |
| Policies | 48 policies in 12 areas (economy, taxes, welfare, labour, education, health, religion, media, security, migration, identity, governance). Some are switches, others have levels. Each country starts where it stood in 2027, and every effect counts from there: cutting Egypt's fuel subsidy saves money and angers people. Some effects fade, and removing a benefit causes anger. A changed policy is locked for 90 days. |
| Decision process | A policy changes the way the country really decides. Where parliament has full powers a law is debated and put to a vote, seat by seat; elsewhere it goes by decree, or a consultative council is heard first. Seats follow election results under each country's electoral system. Opposition blocs submit their own bills. A president or king may veto bills the government did not propose, at a cost in trust; Iran's Guardian Council blocks laws against its views; independent courts may annul changes that cut rights. |
| Economy | Updated monthly: GDP, growth, inflation, unemployment, budget and debt, starting from World Bank figures. Policies cost a share of GDP; a larger deficit pushes prices and debt up. People judge the economy against how it was at the start: rising prices hit the old and the less educated hardest, lost jobs the young. |
| Elections | 23 countries vote on their real calendar. People vote by their bloc support, and the more active groups turn out more. Where elections are not free, the announced result leans towards the government, and the panel shows the true votes beside it. A government that loses hands power to the winning bloc and a new fictional leader. Countries without hand-written blocs get two draft camps. |
| Elites and the street | Seven kinds of elite (army, security, business, clergy, party, tribes, unions) each have power and loyalty. Loyalty moves with policies, the economy, the leader's support and protests, and the panel says why. People protest when approval is low, an election was bent or a benefit was taken away; fear keeps them home where the press and courts are not free. Powerful, disloyal armed forces may stage a coup, and mass protests can topple a ruler whose forces waver. The odds are shown. A ruler can buy an elite's loyalty or crack down, at a price. |
| AI leaders | The player picks a country on the map; AI leaders run the rest. Once a month each leader weighs the policies on its agenda, which turns over month by month, by the approval of its winning coalition, which is wide in a democracy and narrow in an autocracy, by its own convictions, by what the policy costs when the budget is tight, and by the risk of losing power. It acts through the same commands as the player, counts the votes before it submits a bill, vetoes bills it dislikes, and its decisions appear in the news with their motive. |
| Leader personality and memory | Each leader has six traits drawn from the seed: appetite for risk, populism, patience, thrift, paranoia and grudge. They shift how it weighs its options; how it came to power narrows them. Every leader misjudges some decisions. Three months later it looks at the result and learns, and the lesson fades in time. It distrusts coup plotters and elites that grew less loyal despite a concession. No language model is involved. |
| Diplomacy | Every country and four great powers (USA, Russia, EU, China) see each other with an opinion and a trust that remember their causes. Important pairs are hand-written, the rest derived from region and ideology. Countries make statements, give or cut aid, impose sanctions, and offer trade and security treaties that the other side must accept. Each step moves approval by how the people see the other side, and aid, trade and sanctions change the economy. The EU acts only by unanimity, so a single member can veto. Great powers follow simple rules of interest; AI leaders weigh steps like policies, plus their standing abroad. |
| Addresses and information war | A leader addresses the nation by choosing a topic, a stance, a tone, an audience and a channel; the text is put together from short sentences, with no language model. People react by their views, by how much they care about the topic and by whether they get their news from that channel. A promise to change a policy within a year makes the address land harder; keeping or breaking it moves the leader's credibility. The state's grip on each channel comes from press freedom and media policies. Countries run secret propaganda operations in each other's channels, which may be exposed each month. |
| Crises and claims | A country demands something of another (a policy, leaving a pact, lifting sanctions, recognising a territorial claim) and climbs a ladder: warning, open threat, mobilisation, ultimatum. Backing down costs more the higher it climbed. The target gives in or holds out; either side may ask others to stand by it. A refused ultimatum may end in a limited border clash. Leaders misread the other side's strength, so bluffs and wars of misperception happen. Thirteen territorial claims are in the data. |
| War and peace | When an ultimatum runs out, the challenger may go to war instead of a border clash, if the sides share a land border. Guarantors join, security partners are called. No army units: fronts form where the sides' land touches; each country picks a posture (defend, press, attack) and a target per front. The line moves weekly by forces, supply to the capital and urban ground. War weariness hits the young (more with conscription) and the countryside hardest. A peace is bargained: the demand, claimed provinces the winner holds (they change owner with their people), reparations. Leaders' misreadings fade as the front shows the truth. |
| Armies | Five kinds of division (infantry, mechanized, armour, artillery, air defence), each with men, kit, training and morale. Only units that have reached a front fight there; the general staff sends them by the fronts' length and posture, or the player does by hand. Manpower comes from the 18-44 age cells and conscription; the dead leave the population, losses raise war weariness. Kit comes from the store, the home arms industry (levels 0-3) or a great power that is willing to sell. A larger army costs budget and growth. No factories or buildings yet. |
| Interface | The info panel has tabs: Province, Government, People, Opinion, Economy, Foreign. The policy panel is split by area and has parliament, address, crisis, war, army and diplomacy views. Panels can be closed and reopened from the toolbar. The interface is in Turkish only for now. |

![Iran selected, government tab open](docs/images/government.png)

Most numbers are drafts and need calibrating against surveys. Not built yet:
- taxes, monetary policy and trade
- coalition governments and bargaining
- war, bases, mediation, organisations other than the EU, EU accession
- saving and loading

## Architecture

```
core/       Simulation core, plain C# (.NET 10), no engine dependency
  PaxMind.Core         world state, commands, systems, society, politics, modifiers
  PaxMind.Runner       headless runner: performance and determinism checks
  PaxMind.Core.Tests   xUnit tests
game/       Godot 4.8 (.NET) project: map rendering and interface only
tools/      Python data pipelines: map, society, politics
docs/       Design document and decisions (Turkish)
```

- **Deterministic and tick-based.** One tick is one day. Every action, from the player or the AI, enters through a command queue. Countries are computed in parallel from an unchanging snapshot, and commands are applied in a fixed order. A run with many threads and a run with one thread produce the same state hash.
- **Systems run at their own pace.** Public opinion is weekly. Countries are spread over the days of the week, so the load is not concentrated on one day.
- **Content is data.** Countries, opinions, regimes and policies are written in TOML. Python scripts check them and convert them to JSON; the core reads the JSON.
- **Performance is measured all the time.** Ten simulated years with every country active average 0.3 ms per day. The budget for the whole world is 5 ms.

## Building

Requirements:
- .NET 10 SDK
- Godot 4.8 with .NET support (the "mono" build)
- Python 3.14, only to rebuild the data

```
dotnet test core/PaxMind.Core.Tests
dotnet run --project core/PaxMind.Runner -c Release -- --days 3650 --ai --verify --report
```

To play, run `Oyna.ps1` in the repository root. It builds the C# code and starts the game in a maximized window; F11 or the "Tam ekran" button switches to full screen. You can also open the `game` folder in Godot. Godot 4.4 and later run the game inside the editor's small Game tab by default; turn off "Embed Game on Next Play" there to get a normal window. The interface scales with the window. The generated data in `game/assets` is checked in, so you do not need Python to play.

To rebuild the data, see the README in each folder under `tools/` (`mapgen`, `society`, `politics`, then `economy` and `diplomacy`). Run them in that order.

## Data sources

Only sources that allow commercial use are used. Each one is credited in the generated data, and will be credited on an in-game sources screen.

| Data | Source | Licence |
|---|---|---|
| Country and province borders, cities | Natural Earth | Public domain |
| District borders: Egypt, Yemen, Iraq, Syria | geoBoundaries gbOpen | CC BY 3.0 IGO |
| District borders: Jordan | geoBoundaries gbOpen | Public domain |
| Population by single year of age, 2027 | UN World Population Prospects 2024 | CC BY 3.0 IGO |
| Education, urban share, economy | World Bank WDI | CC BY 4.0 |
| Armed forces personnel | World Bank WDI (from the IISS Military Balance) | CC BY 4.0 |
| Budget and debt | Hand-written estimates (`tools/economy/economy_2027.toml`) | — |
| Population grid | GHSL GHS-POP, EU Joint Research Centre | CC BY 4.0 |

Identity groups, opinions, regimes and policies are hand-written estimates with source notes. They are not survey data.

## Licence

No licence has been chosen yet. All rights are reserved by the author.

---

## Türkçe

Pax Mind, günümüz dünyasında ve gerçek sınırlar üzerinde geçen 2D bir büyük strateji oyunu. Odak fetih değil, siyaset:
- toplumun kesimleri: yaş, eğitim, yerleşim, kimlik
- iktidarı ayakta tutan elitler
- kamuoyu
- bilgi savaşı
- ulusa sesleniş

Bilgisayarın yönettiği ülkeler gerçek liderler gibi davranacak. Önce pazarlık yapacaklar ve her kararın iç siyasetteki bedelini hesaba katacaklar. Oyunun içinde dil modeli yok; yapay zekâ siyaset bilimi modellerine dayanıyor. Yaşayan liderlerin adları ve yüzleri kullanılmıyor.

Oyun erken geliştirme aşamasında. İlk harita Balkanlar, Orta Doğu, Mısır ve Moldova'yı kapsıyor (32 ülke); senaryo 1 Ocak 2027'de başlıyor.

Şu an çalışanlar:
- harita
- toplum modeli
- siyasi yapı
- haftalık kamuoyu
- 12 alanda 48 politika; meclis, kanun, kararname ve veto
- diplomasi: dört büyük güç, yardım, yaptırım, anlaşmalar, AB vetosu
- ulusa sesleniş, sözler ve güvenilirlik, kanallar, propaganda operasyonları
- kriz pazarlığı: talepler, tırmanma merdiveni, güvenceler, sınırlı çatışma, toprak talepleri
- savaş ve barış: cepheler, tutumlar, ikmal, savaş yorgunluğu, barış pazarlığı ve il devri
- ordu: 5 tür tümen, insan gücü, genelkurmay ve elle sevk, kayıplar, donanım siparişi
- sekmeli bilgi paneli

Tasarım belgesi: [docs/TASARIM.md](docs/TASARIM.md).
