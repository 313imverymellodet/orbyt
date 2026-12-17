# ORBYT: App Store listing

Paste these into App Store Connect → the app → the 1.0 version (and App Information for name, subtitle, category, privacy URL).
Character counts are checked against Apple's limits.

## App Information

**Name** (27/30)
```
ORBYT: One-Tap Orbit Arcade
```
(The app was created in App Store Connect as `ORBYT`; change the name here before the first submission so it matches Google Play.)

**Subtitle** (28/30)
```
Dodge spikes, chain perfects
```

**Primary category:** Games → Arcade · **Secondary category:** Games → Casual

**Privacy Policy URL:** https://play.mellovibes.io/privacy

**Content rights:** Contains third-party content, with the rights to use it: the Lilita One font (SIL Open Font License 1.1, `unity/Assets/Resources/Fonts/LilitaOne-OFL.txt`) and ads through AdMob. The graphics, sounds and music are made in the game's code.

## Version 1.0

**Promotional text** (161/170, can be changed any time without a new build)
```
One tap. Two orbits. No mercy. Switch orbit at the last second for a PERFECT, play a new DAILY course every day and collect 7 orb skins with the shards you earn.
```

**Description** (1,396/4,000)
```
One tap. Two orbits. No mercy.

Your orb races around two glowing rings. Spikes ride the rings toward you. Tap anywhere to jump between the inner and outer orbit, and switch at the very last second to score a PERFECT. Chain perfects for combo points, collect shards, and keep going: every 25 points the orbit FLIPS direction, the colors change and the speed climbs.

HOW IT PLAYS
• One-thumb controls: tap anywhere to switch orbit
• PERFECT dodges and combos reward nerve, not luck: CLUTCH, INSANE, GODLIKE
• FLIP every 25 points: new direction, new palette, more speed
• A synthwave soundtrack, made in the game's code, that pulses with the rings

KEEP COMING BACK
• DAILY course: a new layout every day. Play it on back-to-back days to grow your streak and earn bonus shards
• ECHO mode (optional): your last run comes back the other way round. Dodge it for +2, outlive it for +5
• 7 orb skins: unlock them with the shards you collect, from EMBER to the color-shifting PRISM
• Share your score from the game-over screen

MADE FOR IPHONE
• Plays offline, no account needed
• Crashed? Watch an optional video to continue the run once, or buy NO ADS once to continue without videos (restore it any time from the title screen)
• Pause any time; the game pauses itself if a call comes in or you leave the app
• Sound and vibration each have their own switch on the title screen

How far can you get?
```

**Keywords** (97/100, comma-separated, no spaces; words already in the name and subtitle are indexed anyway)
```
reflex,hyper,casual,endless,offline,daily,neon,synthwave,space,ring,circle,ball,timing,skins,jump
```

**Support URL:** https://play.mellovibes.io (any page where players can reach you works)

**Marketing URL** (optional): https://orbyt.vercel.app (the browser version; its leaderboard and duels are not in the iOS app)

**Copyright:** `2026 Mello Vibes Games`

**What's New in This Version** (first release, Apple shows this from 1.0.1 on):
```
Welcome to ORBYT! One tap, two orbits, no mercy. Play today's DAILY course and see how far you can get.
```

## Screenshot captions (for the framed store images)
1. Tap anywhere to switch **orbit**
2. Chain **PERFECT** dodges
3. Every 25 points: **FLIP!**
4. How **far** can you get?

The highlighted word is drawn in the title's cyan. To render them again (from the repo root, for each size):
```bash
swift tools/store_shots.swift unity/Assets/Resources/Fonts/LilitaOne.ttf 1320 2868 store/app-store/iphone-6.9/01-switch-orbit.png store/screenshots/1.png "Tap anywhere to switch orbit" "orbit" 139,428,802,1440
```
`store/screenshots/*.png` are the framed Google Play images, so the last argument crops out just the gameplay inside their frame. Fresh simulator captures (no crop argument) would be sharper.

## App Review information
**Notes for the reviewer** (3,490/4,000, kept under 3,500; also the reply if App Review asks for more information under Guideline 2.1):
```
Hello, and thank you for reviewing ORBYT.

1. Purpose and target audience
ORBYT is a casual, single-player arcade game for a general audience (rated 4+). An orb circles two rings; the player taps anywhere to switch between the inner and outer ring and dodge the spikes riding toward them. Every 25 points the orbit reverses direction and the colors change. The value is a quick, skill-based game that plays offline, with a new DAILY course every day and orb skins to unlock.

2. How to access the main features
No account, login or sample files are needed. HOW TO PLAY opens by itself on first launch. Tap PLAY on the title screen, then tap anywhere to switch orbit.
- Title screen: PLAY, the ECHO MODE switch above it, DAILY below it and the skin picker (< and >). SOUND ON/OFF and HOW TO PLAY are at the top left, VIBRATION ON/OFF at the top right.
- Remove Ads (non-consumable in-app purchase, product ID orbyt.remove_ads): the gold NO ADS button (with its price) in the row at the bottom of the title screen. It shows once the App Store returns the product and hides after purchase.
- Restore Purchases: RESTORE, in the same bottom row of the title screen (hidden once Remove Ads is owned).
- Privacy policy: PRIVACY POLICY, in the same bottom row; it opens https://play.mellovibes.io/privacy in Safari. Where Google requires it, AD CHOICES (Google's consent options) joins this row.
- Pause: the II button at the top left during a run opens the pause menu (RESUME, HOME). HOME returns to the title screen and the buttons above. The game also pauses itself in the background.
- Rewarded video (optional, the only ad in the app): after a crash in a PLAY run that scored points, CONTINUE · WATCH AD on the game-over screen plays a video and resumes the run, once per run. With Remove Ads it reads CONTINUE and resumes without a video. No ad plays without that tap.
- Daily: DAILY starts today's course. Playing it on consecutive days adds a shard bonus, shown on the game-over screen. There is no separate daily reward and no video tied to it.
- SHARE SCORE on the game-over screen opens the iOS share sheet with a text summary.

3. External services
- Google AdMob (Google Mobile Ads SDK) with Google's User Messaging Platform consent form: the optional rewarded videos.
- Apple In-App Purchase (StoreKit), through Unity's In-App Purchasing package: buying and restoring Remove Ads.
- Apple App Tracking Transparency: asked once at first launch, after Google's consent form where it applies; ads start either way.
The game runs on the device and saves progress locally. It has no server of its own, no login, no analytics of its own, no AI services and no push notifications, and it does not ask for notification permission.

4. Regional differences
The app works the same in every region. Google's consent form and the AD CHOICES button appear only where required (such as the EEA, the UK and Switzerland), the Remove Ads price is shown in the local currency set by Apple, and how often a video is available depends on Google's ad inventory in that country.

5. Regulated industry and third-party material
The app is a game and is not in a regulated industry. Its only third-party asset is the Lilita One font, under the SIL Open Font License 1.1. All graphics are drawn in code, the app icon was drawn for this game, and every sound effect and the music are synthesized in code at launch; the app contains no licensed models, images, music or sound files.

Thank you,
Mello Vibes Games
```
**Sign-in required:** No

## Age rating answers (expect 4+)
Cartoon or fantasy violence: None · Realistic violence: None · Sexual content or nudity: None · Profanity or crude humor: None · Alcohol, tobacco or drugs: None · Mature or suggestive themes: None · Horror or fear themes: None · Simulated gambling: None · Contests: None · Unrestricted web access: No (PRIVACY POLICY opens one page in Safari) · Medical or treatment information: No · User-generated content / messaging: No (SHARE SCORE only hands text to the iOS share sheet) · In-app purchases: Yes · Advertising: Yes (rewarded, player-initiated)

## App Privacy answers
Data collection: **Yes**. Every row comes from the privacy manifest of Google Mobile Ads (`GoogleMobileAdsResources.bundle`); the App functionality purpose on Coarse location, Product interaction and Performance data comes from Google's consent form (UMP, `UserMessagingPlatformResources.bundle`). Unity IAP (`com.unity.purchasing` 5.4.4) and Unity Services Core declare no collected data, only required-reason APIs, and this build has no RevenueCat, so unlike ORBIT DEPOT there is no Purchases row (the Remove Ads pass is stored on the device). Checked against the manifests in the ORBYT 1.0.0 (1) archive and the package cache; check them again when an SDK is updated.

| Data type | Used for | Linked to user | Used for tracking |
|---|---|---|---|
| Identifiers → Device ID | Third-party advertising, Developer's advertising, Analytics | Yes | Yes |
| Location → Coarse location | Third-party advertising, Developer's advertising, Analytics, App functionality | Yes | No |
| Usage data → Advertising data | Third-party advertising, Developer's advertising, Analytics | Yes | No |
| Usage data → Product interaction | Third-party advertising, Developer's advertising, Analytics, App functionality | Yes | No |
| Diagnostics → Crash data | Analytics | No | No |
| Diagnostics → Performance data | Third-party advertising, Developer's advertising, Analytics, App functionality | No | No |
| Diagnostics → Other diagnostic data | Third-party advertising, Developer's advertising, Analytics | No | No |

## In-app purchase to attach to the version
`orbyt.remove_ads` (`IosRemoveAdsProduct` in `unity/Assets/Scripts/Ads.cs`; unique across the Apple account; Google Play keeps `remove_ads`), non-consumable, $2.99, display name "Remove Ads", description "Get every reward instantly, no videos." Add it under the version's **In-App Purchases** section before submitting, with its review screenshot (the title screen's bottom row with the gold NO ADS button).

**Review note for the purchase:**
```
A one-time, non-consumable purchase: after a crash, CONTINUE resumes the run without a video. Buy it with the NO ADS button at the bottom of the title screen; RESTORE sits next to it.
```

## Required images
| Asset | Size | Count |
|---|---|---|
| iPhone with Dynamic Island (medium, 6.1"/6.3") screenshots | 1206 × 2622 | `store/app-store/iphone-6.3/` (4): the slot App Store Connect asks for |
| 6.9" iPhone screenshots (if a 6.9" slot is shown) | 1320 × 2868 | `store/app-store/iphone-6.9/` (4) |
| 13" iPad screenshots | 2064 × 2752 | not needed: version 1.0 is iPhone-only (iPads run it in iPhone mode) |
| App preview video, iPhone | 886 × 1920, 15–30 s | optional, not made yet |
| Product page header | 3840 × 1646 | optional, not made yet |
| App icon | 1024 × 1024 | comes from the build (`unity/Assets/Android/icon.png`) |
