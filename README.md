<p align="center"><img src="_materials/Brauzer.svg" width="96" alt="Brauzer"></p>

# Brauzer

A private Android browser that does a little more than it shows. It is built on the system WebView (Kotlin), has no account, no cloud and no telemetry, and the APK is under 1 MB.

> Latvian docs: [README.lv.md](README.lv.md)

## What's new

**0.6.0**
- 9 languages: English, Latvian, Lithuanian, Estonian, Russian, Polish, German, Swedish and Norwegian. The app follows the system language; you can change it in Settings → Language.

**0.5.0**
- Swipe the page sideways to go back or forward.
- Reader mode with **"Read it to me"**. It reads aloud in Latvian through Google TTS, and keeps going with the screen off.
- **Read later**: articles are saved for offline reading.
- **Page watchers**: mark a price or a list on any page and get notified when it changes.
- **Data usage** per site, with a monthly mobile-data limit. At 80 % the browser switches to lean mode, at 100 % to text-only mode.
- **Quick hide**: flip the phone face down, shake it or long-press the tabs button.
- Cookie banners are rejected automatically, but age confirmations are never touched.

**0.4.0**
- Tab grid with previews, groups and drag & drop.
- Pull to refresh.
- New icon.
- Update check.

**0.3.0**
- Extensions (`.zip`, content scripts).
- Media and HLS downloader.

**0.2.0**
- Filter lists and an element blocker.
- Bookmarks.
- Slow-network modes.

## Features

**Browsing**
- Tabs with live previews, colour groups, drag to reorder, swipe to close.
- Bottom bar.
- Desktop or mobile view per tab.
- Light, dark or system theme.
- Pull to refresh, and swipe left or right for back and forward.
- Incognito tabs.

**Privacy and blocking**
- Built-in ad and tracker blocker with filter lists.
- Hide any element by tapping it.
- Pop-up and overlay closer.
- Automatic cookie banner rejection.

**Reading**
- Reader mode with adjustable text size.
- Text to speech with a paragraph highlight and speed control.
- Read later, available offline.

**Watching and saving**
- Page watchers check in the background and notify you about changes.
- Media and HLS (.m3u8) downloader, which saves MP4.

**Slow or expensive internet**
- Lean and minimal modes.
- Per-site data statistics.
- A monthly mobile-data limit that takes care of itself.

**Second space**

There is more than one room here. It has its own history, passwords and tabs. Nothing in the first one tells you it exists. If you need it, you will know how to get in.

## Extensions
See [extensions/README.md](extensions/README.md). An extension is a `.zip` with a `manifest.json` and content scripts. You install it from the device, and it shows its permissions before installing.

## Build
Requirements:
- Android Studio toolchain: AGP 9, Gradle 9, JDK 21.
- minSdk 29, targetSdk 36.

```
./gradlew assembleRelease
```

---
Made by Jazekss.
