# Xbox & PC crossplay — ontwikkel- en releaseplan

Status: uitgesteld tot na PC-polish en expliciet akkoord van eigenaar; geen implementatie of console-test uitgevoerd. Bijgewerkt 2026-11-29.
Tracking: [epic #248](https://github.com/mlemson/conductor-chaos/issues/248).
Dit is een overkoepelend plan; maak afgebakende uitvoerissues volgens AGENTS.md. Geen tweede gameplay-, input- of netwerksysteem.

## Doel en platformkeuze

- Voorkeur: ID@Xbox → native Xbox GDK-build → besloten Xbox Playtest in Partner Center → eventueel officiële Xbox Store-release.
- Eerste doelplatformen: Windows x64 en Xbox Series X|S. Xbox One pas na prestatie- en supportbesluit; niet nodig voor de eerste alfa.
- Optionele tussenstap: retail Xbox Developer Mode/UWP voor een lokale technische proef indien ondersteund door de gebruikte Unity-versie en packages. Geen vereiste voor vrienden en geen vervanging voor native GDK of certificering.
- Vier spelers (bijv. twee pc's, twee Xbox-consoles) via internet vanuit verschillende huizen, met één gedeelde lobbycode; geen routerpoorten of eigen server nodig indien Relay geschikt blijkt. Zes spelers als apart schaaldoel. Solo blijft werken.
- Eén codebasis en scenes, afzonderlijke buildprofielen, platformadapters voor identiteit, privileges, uitnodigingen, lifecycle en distributie. Xbox Play Anywhere/cross-save zijn optionele latere doelen, niet hetzelfde als crossplay.

## Huidige uitgangspositie (main, gecontroleerde bestanden)

- ProjectSettings/ProjectVersion.txt: Unity 6000.6.8f1.
- Packages/manifest.json: NGO 2.13.3, Multiplayer Services 2.4.1, Input System 1.20.1, URP 17.6.0.
- Zie bestaande issues #3 (netwerkkeuze), #79 (lobbyspelers), #91 (joincode/uitnodiging), #217 (eerste dienst). Controleer huidige implementatie en open PR's vóór uitbreidingen; aanwezigheid van packages is geen bewijs van werkende Relay of Xbox-compatibiliteit.
- Serverautoriteit over trein, passagiers, deuren, grip, bagage, botsingen en echte ontsporing blijft verplicht. Zie PHYSICS_MOVEMENT.md, DERAILMENT_PHYSICS.md en TESTPLAN.md.

## Voorfase — eerst PC-polish, geen externe kosten

Besluit eigenaar 2026-11-29: eerst een gepolijste, stabiele en leuke PC-game. Geen ID@Xbox-aanmelding, pitch, gameplayvideo voor de aanvraag, betaalde licenties, devkit of betaalde diensten in deze fase. Xbox-aanmelding is geen blocker voor PC-ontwikkeling.

- Prioriteit: stabiele multiplayer op PC (trein, spelers en objecten), goede controls en gamefeel, complete levels/objectives, consistente UI/art/audio, prestaties en vriendentests op PC.
- Houd consoleportabiliteit in het achterhoofd: hergebruik Input System, platformneutrale gameplay en netwerkinterfaces. Controllerondersteuning op PC mag als reguliere gameplayverbetering worden opgepakt; geen console-specifieke implementatie zonder apart besluit.
- Gate: eigenaar beoordeelt een gepolijste PC-build en geeft expliciet groen licht voordat M0 of console-specifieke taken starten. Extern budget blijft €0 totdat eigenaar anders besluit.
- Registratiepoging gaf Access denied (1003); exacte oorzaak niet vastgesteld. Later opnieuw starten via [officiële Xbox-partnerpagina](https://developer.microsoft.com/en-US/games/partner/) en [registratiehandleiding](https://learn.microsoft.com/en-us/gaming/game-publishing/onboarding/onboarding-register). Microsoft adviseert een apart persoonlijk Microsoft-account voor de studio; eventueel privévenster gebruiken. Geen account nu nodig.

## M0 — ID@Xbox en budget (pas na groen licht voor Xbox)

- [ ] Eigenaar registreert als Xbox-partner en dient ID@Xbox-aanvraag in; pitch, korte gameplayvideo, screenshots, doelgroep, platforms, co-op en planning voorbereiden. Vraag naar geschiktheid van individuele ontwikkelaar, overeenkomsten en eventuele bedrijfs-/belastinggegevens.
- [ ] Conceptgoedkeuring, NDA, titel-/GDK-overeenkomsten, Partner Center en toegang tot Unity Xbox-module regelen. Vraag Microsoft expliciet naar ontwikkelhardware (prijzen/leenmogelijkheden), Unity Preferred Platform-licentie, certificering en commerciële voorwaarden. Geen aanschaf of contract zonder expliciet akkoord.
- [ ] Controleer of huidige Unity-editor, NGO, Transport, UGS en eventuele native plugins ondersteund zijn voor GDK. Kies een ondersteunde editorversie alleen na impactanalyse; PC-build mag niet breken.
- [ ] Optioneel: persoonlijke Developer Mode activeren via gratis individuele registratie indien beschikbaar; maak minimale UWP x64/IL2CPP-proef, controleer packaging, input, graphics, netwerk en geheugen. Stop als de route te veel extra onderhoud vraagt. Deel geen GDK/NDA-materiaal of sleutels in de openbare repo.
- Exit: schriftelijk overzicht van toegang, licenties, benodigde hardware, kosten en gekozen route; eventuele blockers bekend.

## M1 — Native Xbox technische spike

- [ ] Maak afgeschermde GDK-buildconfiguratie voor Series X|S; houd Windows build intact. Volg officiële Unity/Microsoft documentatie; SDK's, consolepackages, certificaten en credentials niet committen.
- [ ] Bouw eerst een bestaande eenvoudige scene, daarna menu en één bestaande servicelevel. Installeer op toegestane Xbox-ontwikkelhardware, controleer boot, render, audio, input, opslag, netwerk en logs.
- [ ] Maak reproduceerbare buildinstructies en versie-/protocolidentificatie, met private artifacts waar vereist. Onderzoek memory, CPU/GPU en framepacing op Series S en X; 60 fps is een streefdoel, geen bewezen resultaat.
- Exit: Windows-regressiecheck en een native Xbox-build daadwerkelijk gestart op hardware, of concrete blocker. Optionele UWP-build apart labelen.

## M2 — Controller en platform UX

- [ ] Hergebruik Input System actions voor beweging, camera, springen, grijpen links/rechts, klimmen, fysiek objectgebruik en treinbediening. Voorstel LT/RT grip, A springen, sticks bewegen/kijken; exacte mapping en feel met eigenaar afstemmen. Geen contextknop die verplichte fysieke handinteractie vervangt.
- [ ] Controller ook op PC; dynamische knopglyphs, deadzone/sensitivity, menu focus/navigatie, terugknop, tekstinvoer voor lobbycode, controllerdisconnect en toegankelijkheid. UI-stijlgids en bestaande componenten volgen.
- [ ] Console lifecycle: profiel aanmelden/wisselen/afmelden, suspend/resume/Quick Resume, reconnect, opslag, veilige foutmeldingen en terug naar menu.
- Exit: hele eerste dienst en menu's zonder toetsenbord/muis speelbaar, geen regressie voor PC-input.

## M3 — Crossplay en online services

- [ ] Inspecteer bestaande sessies/lobby/transport; hergebruik NGO en Multiplayer Services. UGS Sessions/Relay kandidaat, geen verplichting: verifieer transport, platformondersteuning en Xbox-certificering met Unity en Microsoft. Indien ongeschikt, kies een goedgekeurd alternatief (Xbox-services + passend transport/backend); geen tweede netwerksimulatie.
- [ ] Platformidentiteit koppelen en Xbox network services/privileges toepassen waar vereist (multiplayer, cross-network play, communicatie, uitnodigingen, privacy/parental controls). Lobbycode mag geen blokkades omzeilen. Geen anonieme identiteit als vervanging voor verplichte Xbox-authenticatie.
- [ ] Versie/protocolmatch, niet-voorspelbare tijdelijke joincodes, host/join/leave, timeouts, disconnect en duidelijke foutafhandeling. Host vertrek eindigt sessie netjes tenzij later afzonderlijke host migration wordt gebouwd.
- [ ] Gescheiden test-/productieomgeving, server-side validatie, minimale telemetry zonder PII, geen geheimen in git, limieten/alerts op verbruik. Geen automatische betaalde dienst activeren.
- Exit: PC-host + Xbox-client en omgekeerd, over verschillende netwerken, een echte sessie met dezelfde gameplay en geen handmatige port forwarding; vervolgens Xbox-Xbox en PC-PC regressie.

## M4 — Crossplay alfa QA

- [ ] Eerst 2 spelers, daarna 4 gemengde spelers met een complete rit. Zes spelers als eigen testissue. Test herhaalbaar met build-ID, hardware, host, latency/jitter/loss, FPS/frame times en relevante logs.
- [ ] Kritieke regressies: stotterende trein, lopen en springen in rijdende wagon, grijpen/klimmen, kolen/voorwerpen die verspringen, gezamenlijke deur, botsing/ontsporing, objectives en einde rit. Check geen dubbele ownership, onbedoeld uit de wagon vallen of uiteenlopende gedeelde state.
- [ ] Test reconnect/disconnect, mismatched versies, privacy/privilege geweigerd, suspend/resume en inputdisconnect. Meet tolerantie/acceptabele framerate in overleg; geen claim van geslaagde test zonder bewijs.
- Exit: vier spelers op gemengde platformen spelen één volledige dienst zonder blocker; open bugs gerangschikt en reproduceerbaar.

## M5 — Besloten Playtest op retail Xbox/PC (voorkeur voor vrienden)

- [ ] Na ID@Xbox-toegang: Xbox Game-product aanmaken in Partner Center, IARC-leeftijdsclassificatie invullen, gamepackages uploaden, benodigde Xbox services correct configureren en RETAIL gameplay-instellingen publiceren waar vereist.
- [ ] Known-user audience group met vrijwillig verstrekte Microsoft-accounts van testers; bewaar die uitsluitend in Partner Center, nooit in GitHub. Services > Xbox Playtest: private test met PC- en Series X|S-package, start/einddatum of handmatig stopzetten. Controleer huidige uploadregels, eventuele Xbox One aparte playtest en toegang.
- [ ] Vrienden installeren via Full Library > Playtest op console of Xbox app > Library op PC (of officiële deeplink). Geen Dev Mode op hun console, geen publieke Store-pagina, geen betaalde test. Controleer eventuele multiplayer-abonnementsvereisten voor testaccounts; niet als gratis garanderen.
- [ ] Bevestig dat ongenodigde accounts niet kunnen installeren; test gemengde lobby, update packages en intrekken toegang; verzamel feedback via een besloten kanaal. Insider Program optioneel voor grotere groepen/feedbacktools.
- Exit: vrienden installeren zelfstandig op retail Xbox en spelen met PC-vrienden. Test is besloten en omkeerbaar. Playtest heeft geen volledige releasecertificering nodig, maar wel geldige IARC en platformvereisten.

## M6 — Optionele openbare Xbox Store-release

- [ ] Go/no-go eigenaar op basis van kosten, stabiliteit en plezier. Kies prijsmodel (betaald of free-to-play), commerciële voorwaarden, territoria en gewenste platforms; Game Pass is niet vereist of gegarandeerd.
- [ ] Certificering/Xbox Requirements, inclusief privileges/cross-network, lifecycle, netwerkfouten, save, prestaties en accessibility; alle blockerbugs verhelpen. Microsoft beoordeelt release, niet alleen technische build.
- [ ] Store metadata: logo/key art, screenshots, trailer, beschrijving, ratings, privacybeleid, support, licenties van muziek/art/fonts/plugins en correcte rechten; fiscale/supplier- en uitbetalingsgegevens. Geen publicatie zonder eigenaarbesluit.
- [ ] Releaseplanning en support: test-/releasebuilds, updates, monitoring, kostenalerts en rollback/incidentprocedure. Cross-save/Play Anywhere alleen na aparte keuze.
- Exit: certificering goedgekeurd, budget/overeenkomsten akkoord, eigenaar autoriseert publicatie.

## Kosten en beslismomenten (indicatief, geen aankoopautorisatie)

| Onderdeel | Verwachting / te bevestigen |
| --- | --- |
| ID@Xbox-aanmelding en Xbox-partnerregistratie | Geen aanvraag-/registratiekosten volgens Microsoft. |
| Individueel Microsoft Store-account | Gratis via nieuwe registratieflow; ID@Xbox-onboarding apart volgen. |
| Developer Mode / UWP | Mogelijk kosteloos met bestaande hardware en toepasselijke licenties; compatibiliteit nog niet getest. |
| Native Unity Xbox | Unity Pro of door platformhouder verstrekte Preferred Platform-licentie. Vraag eerst naar gratis licentie; anders officiële 2026-prijs: USD 2.310 per seat/jaar vooruitbetaald of USD 210/maand met jaarverplichting; lokale EUR-prijs/btw verifiëren. |
| GDK/devkit | Toegang via Microsoft; prijs/leenregeling niet bevestigd. Vraag vóór aanschaf. |
| UGS Relay | Gratis limiet: 50 gemiddelde maandelijkse CCU plus beperkte bandbreedte; monitor beide. Boven gratis limiet kosten of blokkade, afhankelijk van billing. |
| IARC leeftijdsclassificatie | Gratis volgens IARC. |
| Besloten Playtest | Geen verkoop/openbare release; kosten voor benodigde ontwikkeltools/hardware en services blijven mogelijk. |
| Store-release | Geen aanvraagfee; specifieke certificerings-/publicatievoorwaarden, revenue share en eventuele andere kosten verifiëren in actuele overeenkomsten. |
| Overig | QA, porting, assets, privacy, marketing en support afhankelijk van eigen inzet/uitbesteding. |

Streef naar €0 externe kosten voor de eerste technische proof. Geen garantie dat native playtest of officiële release kosteloos is. Geen betaalde Unity-licentie, devkit, backend of andere dienst bestellen zonder eigenaarakkoord.

## Officiële bronnen (geraadpleegd 2026-11-29)

- [Xbox partner onboarding / gratis aanvraag](https://learn.microsoft.com/en-us/gaming/game-publishing/onboarding/overview)
- [Join ID@Xbox](https://learn.microsoft.com/en-us/gaming/game-publishing/onboarding/onboarding-submit-game-concept)
- [Partner Center Playtest — voorwaarden en distributie](https://learn.microsoft.com/en-us/gaming/game-publishing/concepts/playtest-preview)
- [Xbox prerelease testing](https://learn.microsoft.com/en-us/gaming/game-publishing/publishing-processes/managed-creators/publishing-processes-prerelease)
- [Unity console licensing](https://unity.com/solutions/console), [Xbox module access](https://unity.com/pages/platform-installation), [Unity Pro](https://unity.com/products/unity-pro)
- [Unity 2026 pricing](https://unity.com/products/pricing-updates), [IARC FAQ](https://www.globalratings.com/faq/)
- [UGS pricing](https://unity.com/products/gaming-services/pricing), [billing](https://docs.unity.com/en-us/services/pricing-and-billing)
- [Xbox requirements](https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests), [Store policies](https://learn.microsoft.com/en-us/windows/apps/publish/store-policies-and-code-of-conduct)
- [Gratis individuele Store-registratie](https://learn.microsoft.com/en-us/windows/apps/publish/whats-new-individual-developer)
