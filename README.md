# Byte Pop - Unity

![Four Byte Pop screens on a phone: a puzzle level, the home screen with the Golden Bytes event, the Sign in with Apple sheet, and an App Store sandbox purchase](Tools/Art/byte-pop-screens.webp)

## Overview

Byte Pop is a portrait mobile puzzle game from AccelByte. It is a sample project that shows how to use AccelByte Gaming Services (AGS) in a free-to-play mobile game. The puzzle runs on the device, and AGS handles everything around it:

* **Access:** login with Device ID, email, Google or Apple, account upgrade and linking, password reset, legal agreements and account deletion.
* **Play:** Lobby, player profile, and Cloud Save to continue on another device.
* **Engagement:** Statistics, a level reward, and a weekly challenge.
* **Monetization:** a coin wallet, a shop with scheduled and level-based offers, and native Apple and Google purchases.

To learn how the game uses AGS, follow the tutorial [Build mobile games with AGS](https://docs.accelbyte.io/gaming-services/tutorials/mobile-games/).

## Prerequisites

* Use **Unity Editor** 6000.7.0f1.
* To build for Android, install **Android Build Support** with the SDK, NDK and OpenJDK. To build for iOS, install **iOS Build Support**; you also need a Mac with Xcode.
* An AGS account that can create and manage a game namespace in the Admin Portal.

## Clone Byte Pop

Run the following git command to clone the game.
```batch
git clone git@github.com:AccelByte/accelbyte-unity-bytepop-game.git
```

The project uses the [AccelByte Unity SDK](https://github.com/AccelByte/accelbyte-unity-sdk) and its [Google](https://github.com/AccelByte/accelbyte-unity-sdk-google) and [Apple](https://github.com/AccelByte/accelbyte-unity-sdk-apple) extensions. Unity downloads them when you open the project for the first time.

## Open Byte Pop in Unity

1. From Unity Hub, go to the Projects sidebar and click Open in the project panel.
2. In the file browser, select the Byte Pop project folder and click Open.
3. Byte Pop is added to the project panel with its Editor version. Click the project to open it in the Unity Editor.

## Set Up AGS

Byte Pop needs a game namespace with a shop, statistics, a weekly challenge and three events. A script creates all of it for you with the AGS CLI.

### Set up with the script

1. Install [Python](https://www.python.org/downloads/) 3.9 or newer and the [AGS CLI](https://github.com/AccelByte/accelbyte-ags-cli/releases/latest).
2. In the Admin Portal, create an empty game namespace.
3. In the Byte Pop folder, run the script. On Windows:
   ```batch
   .\setup_ags.bat
   ```
   On macOS or Linux:
   ```bash
   bash setup_ags.sh
   ```
4. Enter your namespace and base URL, then sign in in the browser. If the CLI asks for a client ID and you don't have one, press Enter. It gives you a link to create one.
5. Check the list of what will be created, then type your namespace to continue.

The script also connects the game to your namespace. It writes the SDK config files, sets `namespaceId` in [BytePopDeployment.json](Assets/Resources/BytePopDeployment.json), and empties `appleProducts` and `googleProducts` there, so that phones sell the bundles for coins too. It also clears `privacyPolicyUrl`, because that link is AccelByte's own policy.

It never deletes or changes existing game data. It publishes only the Byte Pop items in your store, and it stops if one of them has unpublished edits. If it stops halfway, run it again and it creates the rest. To only see what is missing, add `--preview`.

These need your own accounts or documents, so the script doesn't set them up:

* **Google and Apple login:** set up both login methods in AGS. [Log in with Apple and Google](https://docs.accelbyte.io/gaming-services/tutorials/mobile-games/native-login/) shows each step. For Google, also add `"GoogleWebClientId"` next to `ClientId` in `Assets/Resources/AccelByteSDKOAuthConfig.json`. Its value is the client ID of the **web application** client in Google Cloud. Without it, the Google button shows but login fails. The game shows the Google button on Android and the Apple button on iOS. To hide them, turn off **Show Native Providers** on the `LoginController` in the scene.
* **Real-money bundles:** see [Sell the bundles for real money](#sell-the-bundles-for-real-money).
* **Legal agreements:** publish your Terms of Use and Privacy Policy in AGS Legal with the tags `terms` and `privacy`. Players must accept required documents after they sign in. If you host your privacy policy on your own site, set `privacyPolicyUrl` in `BytePopDeployment.json`. The game opens it when AGS Legal has no policy.

> The game client updates the statistics itself, so a modified client could report false wins. That is fine for a sample. A game with a real economy should check gameplay on a trusted server.

### Change the event

The card on the Home screen shows the weekly challenge, which gets a new goal every Monday. To show an event instead, without a new version of the game:

1. In the Admin Portal, go to Online > Cloud Save > Game Records and open `bytepop-featured-event`.
2. Change the value of `event` to one of these codes:

   | Code | The card shows |
   |---|---|
   | `bytepop-weekly-star-sprint` | The weekly challenge (default) |
   | `bytepop-event-byte-sprint` | Byte Sprint: complete 3 levels |
   | `bytepop-event-color-rush` | Color Rush: collect 20 yellow Bytes |
   | `bytepop-event-golden-bytes` | Golden Bytes: collect 15 gold Bytes |

3. Restart the game.

Each event has its own card image, stored in Cloud Save. [Update game content remotely](https://docs.accelbyte.io/gaming-services/tutorials/mobile-games/remote-content/) explains how this works.

### Set up by hand

You can skip this if you used the script. It creates the same things.

**Connect the game**

1. In the Admin Portal, create a **Public** IAM client for the game, with the redirect URI `http://127.0.0.1`.
2. Enable the **Device ID** login method in your namespace.
3. Create `Assets/Resources/AccelByteSDKConfig.json` with your namespace and base URL:
   ```json
   {
     "Default": {
       "Namespace": "YOUR_GAME_NAMESPACE",
       "BaseUrl": "https://YOUR_AGS_BASE_URL",
       "EnableDebugLog": false,
       "RandomizeDeviceId": false,
       "UsePlayerPrefs": false,
       "EnablePresenceBroadcastEvent": false,
       "EnableClientAnalyticsEvent": false,
       "EnablePreDefinedEvent": false,
       "EnableGameTelemetryStartupAutoSend": false
     }
   }
   ```
4. Create `Assets/Resources/AccelByteSDKOAuthConfig.json` with your client ID. Leave the secret empty; the game refuses to start with one.
   ```json
   {
     "Default": {
       "ClientId": "YOUR_PUBLIC_CLIENT_ID",
       "ClientSecret": ""
     }
   }
   ```
5. In [BytePopDeployment.json](Assets/Resources/BytePopDeployment.json), set `namespaceId` to your namespace. It must match `AccelByteSDKConfig.json`, or the game stops at startup. Also change two things that belong to AccelByte's own game:
   * Empty `appleProducts` and `googleProducts` (`[]`), so that phones sell the bundles for coins.
   * Replace or clear `privacyPolicyUrl`.

Git ignores the two SDK config files, so your settings stay on your machine.

**Create the game's data**

The game looks for these names in your namespace. To use other names, change them in [BytePopDeployment.json](Assets/Resources/BytePopDeployment.json) too, where that file lists them.

| Service | Create |
|---|---|
| Currency | `COIN`, virtual, no decimals |
| Store | A published store with the category `/bytepop-shop`, region `US` and language `en` |
| Items | `bytepop_hammer`: in-game item, consumable, 1 use, 100 COIN<br>`bytepop_coin`: coins item worth 1 COIN, hidden, used by rewards and bundles<br>`bytepop_starter_bundle`: bundle of 100 coins and 1 hammer, 150 COIN, for players below level 10<br>`bytepop_advanced_bundle`: bundle of 500 coins and 5 hammers, 750 COIN, for players from level 10<br>`bytepop_hammer_x2`, `bytepop_hammer_x3`, `bytepop_hammer_x5`: bundles of hammers for 150, 250 and 400 COIN |
| Shop display | `bytepop-shop`, with three sections:<br>`bytepop-shop-base` sells `bytepop_hammer`<br>`bytepop-shop-weekly` rotates through the hammer bundles, one each week<br>`bytepop-targeted-bundles` holds the Starter and Advanced bundles |
| Statistics | Updated by the client: `bytepop-current-level`, `bytepop-level-completed`, `bytepop-tiles-popped`, `bytepop-yellow-popped`, `bytepop-gold-popped`. All except `bytepop-current-level` are increment-only. |
| Statistic cycle | `bytepop-weekly`: weekly, reset on Monday 00:00 UTC, with the four increment-only statistics |
| Reward | `bytepop-level-win`: 75 `bytepop_coin` each time `bytepop-level-completed` goes up |
| Challenges | `bytepop-weekly-star-sprint`: weekly rotation with the same reset time as the cycle, and one active goal picked at random<br>`bytepop-event-byte-sprint`, `bytepop-event-color-rush`, `bytepop-event-golden-bytes`: the same settings, each with only the goal that has the same code |
| Cloud Save game record | `bytepop-featured-event` with the value `{ "event": "bytepop-weekly-star-sprint" }`. Set Write Permission to **SERVER**. |
| Cloud Save game files | One card image for each event, with the event's code as its key. Set Write Permission to **SERVER**, or the game ignores it. The images are in [Tools/ags_setup/images/panels](Tools/ags_setup/images/panels). Without them, the card is purple. |

The weekly challenge uses these goals. The card shows the goal's name and description.

| Goal | Name | Requirement in the `bytepop-weekly` cycle | Reward |
|---|---|---|---|
| `bytepop-event-byte-sprint` | Byte Sprint | `bytepop-level-completed` is at least 3 | 50 `bytepop_coin` |
| `bytepop-event-color-rush` | Color Rush | `bytepop-yellow-popped` is at least 20 | 100 `bytepop_coin` |
| `bytepop-event-golden-bytes` | Golden Bytes | `bytepop-gold-popped` is at least 15 | 150 `bytepop_coin` |

AGS picks a new goal every Monday, but the first one needs the AGS CLI. After you create the goals, run these commands, one for each challenge:

```batch
ags challenge challenges randomize --namespace YOUR_GAME_NAMESPACE --challenge-code bytepop-weekly-star-sprint
ags challenge challenges randomize --namespace YOUR_GAME_NAMESPACE --challenge-code bytepop-event-byte-sprint
ags challenge challenges randomize --namespace YOUR_GAME_NAMESPACE --challenge-code bytepop-event-color-rush
ags challenge challenges randomize --namespace YOUR_GAME_NAMESPACE --challenge-code bytepop-event-golden-bytes
```

### Sell the bundles for real money

This is optional. Without it, the Starter and Advanced bundles cost coins. With it, phones show the store's price instead, and the Editor still uses coins.

For the full steps, see [Sell items with native in-app purchases](https://docs.accelbyte.io/gaming-services/tutorials/mobile-games/native-iap/).

1. In Unity, open the Player Settings and set your own bundle ID for iOS and package name for Android.
2. Create two products in App Store Connect (consumable) and Google Play Console (one-time): `bytepop_starter_bundle` and `bytepop_advanced_bundle`. The product IDs must be the same as the AGS item SKUs.
3. In the Admin Portal, set up in-app purchases for Apple and Google with the same bundle ID and package name. AGS uses this to check each purchase before it grants the bundle.
4. In [BytePopDeployment.json](Assets/Resources/BytePopDeployment.json), list both SKUs in `appleProducts` and `googleProducts`. Leave a list empty to keep selling for coins on that platform.
5. Test with a signed build: an App Store sandbox account on iOS, or a license tester on a Google Play internal test. Buy a bundle, check that the coins and hammers arrive, then buy it again.

If the store's price doesn't load, the button shows "Store unavailable". It never falls back to coins.

The game also has code for a pack of 1,000 coins (`bytepop_coins_1000`). It is turned off with `nativeIapEnabled` and hasn't been tested with the real stores, so use the bundles as your example.

## Run Byte Pop

### Run via Editor

1. Open the Byte Pop project in the Unity Editor.
2. In the Project window, go to Assets > BytePop > Scenes and double-click the BytePop scene file.
3. Use **Byte Pop > Preview** to choose a small, standard or tall phone size.
4. Press Play and choose **Login with Device ID**.

### Run via Packaged Game

1. Open the Byte Pop project in the Unity Editor.
2. For iOS, set your own bundle ID in the Player Settings. With a free Apple account, also turn off **Byte Pop > iOS: Sign in with Apple capability**. Apple login won't work in that build.
3. Go to File > Build Profiles, choose Android or iOS and click Build.
4. On Android, install the `.apk` on your phone. On iOS, open the exported project in Xcode, choose your own team and run it on your iPhone.

### Tested phones

| Phone | Platform |
|---|---|
| iPhone 14 Pro Max | iOS |
| Xiaomi 14T | Android |
| Samsung Galaxy A13 | Android |

### Build from command line

Run these from the project folder, with the Editor closed:

1. Build Android run: `Unity.exe -batchmode -quit -projectPath . -buildTarget Android -executeMethod BytePop.EditorTools.BytePopBatchBuild.Android`
2. Export iOS run: `Unity -batchmode -quit -projectPath . -buildTarget iOS -executeMethod BytePop.EditorTools.BytePopBatchBuild.IOS`

The Android command and builds from the Editor use Unity's debug key by default. They are for testing: Google Play doesn't accept them, and Android won't install them over an app signed with another key.

For a signed Google Play bundle, set the environment variables `BYTEPOP_KEYSTORE` (path to the keystore), `BYTEPOP_KEYSTORE_PASS`, `BYTEPOP_KEY_ALIAS` and `BYTEPOP_KEY_PASS`. Then run the Android command with `BytePopBatchBuild.AndroidRelease` and add `-versionCode <number>`.

To sign an iOS export with a provisioning profile, use `Tools/build_ios_adhoc.sh`. For the iOS Simulator, use `Tools/build_ios_simulator.sh`.

### Run the tests

In Unity, go to Window > General > Test Runner, choose EditMode and click Run All. The tests use fakes, so they don't contact AGS.

## Project Structure

| Folder | Contents |
|---|---|
| `Assets/BytePop/AGS` | Wrappers for the AccelByte SDK, grouped by service area. Start here to see how the game uses AGS. |
| `Assets/BytePop/App` | Login flow, screens and the current game session |
| `Assets/BytePop/Game/Domain` | Puzzle rules in plain C# |
| `Assets/BytePop/UI`, `Assets/BytePop/Prefabs` | Views, theme and prefabs |
| `Assets/BytePop/Tests` | EditMode tests |
| `Tools` | AGS setup script, iOS build scripts, UI checks and the audio generator |

A login goes `LoginScreenView` → `LoginController` → `AuthWrapper` → SDK. Other features follow the same pattern: views show state, controllers decide what happens next, and only the wrappers call the SDK.

## Assets and Licenses

* **Art:** the backgrounds, sprite sheets and characters were made for Byte Pop with OpenAI image generation.
* **Font:** [Fredoka](https://github.com/google/fonts/tree/main/ofl/fredoka), under the [SIL Open Font License](Assets/BytePop/Art/Fredoka-OFL.txt).
* **Audio:** the music and sound effects are made by [generate_audio.py](Tools/generate_audio.py), with no recorded samples or third-party audio.
* **Google and Apple logos:** trademarks of their owners. See [their sources](Tools/Art/README.md).

## License

Byte Pop is released under the [Byte Pop - Sample Code License](LICENSE.md).
