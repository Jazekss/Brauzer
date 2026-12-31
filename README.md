<p align="center"><img src="_materials/Brauzer.svg" width="96" alt="Brauzer"></p>

# Brauzer

A private browser for **Android and Windows** that does a little more than it shows. The Android app is built on the system WebView (Kotlin) and its APK is only 2 MB; the Windows app uses WebView2 (C#/WPF) and comes as an installer or a single portable `.exe`. No account, no telemetry – the optional sync between your phone and PC is end-to-end encrypted.

**[Extension store](https://jkdizains.lv/apps/brauzer/extensions/)** · **[Download](https://github.com/Jazekss/Brauzer/releases/latest)** · **[Website](https://jkdizains.lv/apps/brauzer/)**

> Latvian docs: [README.lv.md](README.lv.md)

<p align="center">
  <img src="docs/screenshots/1_main.png" width="49%" alt="Brauzer on Windows">
  <img src="docs/screenshots/6_newtab.png" width="49%" alt="New tab page on PC and phone">
  <img src="docs/screenshots/2_video.png" width="49%" alt="Video download">
  <img src="docs/screenshots/3_ext.png" width="49%" alt="Built-in blocker and extensions">
  <img src="docs/screenshots/4_bm.png" width="49%" alt="Bookmark folders with icons">
  <img src="docs/screenshots/5_sync.png" width="49%" alt="Encrypted sync">
</p>

## What's new

**Windows 0.2.39**
- **Faster downloads in parts** (Windows): files from 10 MB are downloaded over several connections at once when the server allows it, and the progress bar shows each part in its own colour. The gain depends on the server: it helps most where the speed of a single connection is limited. If the server doesn't support it, the download simply continues as usual. Off, 4 or 8 connections in the settings.
- Such downloads can be paused and continue after Brauzer is restarted.
- **Incognito downloads** disappear from the downloads list when the incognito tabs are closed and are never written to the history. The files themselves stay in your folder.
- The downloads panel is wider and shows a new download right away, even when it is already open.

**Android 0.9.24 · Windows 0.2.38**
- **Sign-in windows work**: «Continue with Google / Facebook» and similar windows open in their own small window with the site's address on top and close when you are done – no more empty tab (Windows).
- **Cookie and privacy notices are now accepted** instead of rejected, because some sites break without it. Age checks are never touched. On Windows you can switch back to rejecting in the settings.
- **Passwords**: our «show password» eye is hidden when the page has its own; changed passwords and sign-in forms without a regular button are saved correctly; a site's address is never saved or filled in as a password, and old entries like that are marked so you can delete them.
- **Sync**: deleted bookmarks and passwords no longer come back from another device. New-tab links now sync between phone and PC, and «Add» is always first.
- The music player on the new tab page follows the dark theme.
- Android – **Bookmarks like on the PC**: folders and order come over from the PC, with search, site icons and moving between folders. «Add ★» is the first button above the address bar, followed only by bookmarks you added yourself. A ★ button in the tab view and an entry in the menu open the list; a bookmarks bar at the top can be turned on in the settings.
- Android – the [extension store](https://jkdizains.lv/apps/brauzer/extensions/) opens on the phone: JSON & code formatter, font inspector, page storage and form filler.
- Windows – right-clicking a user name or password keeps the selection, and password fields have «Copy password» (kept out of the Win+V history).

**Android 0.9.23 · Windows 0.2.37**
- **New tab page**: greeting, clock and a sky that follows the time of day and the weather (big weather icon with temperature and wind for the place you type in), your most used links (hold or right-click to pin, rename or remove; up to 8), tasks with tick-off, a **random wheel** that decides for you, notes, countdown and timer. Turn blocks on or off in the page's own settings, or switch the whole page off.
- **News about what you like**: pick topics or type your own words separated by commas; articles come with pictures in the language you choose. Basic topics come straight from news sites, extra topics and your own words are searched in Bing News – without cookies.
- **Music**: add a Spotify or SoundCloud playlist and it keeps playing in the background (Spotify plays previews until you sign in).
- **Passwords**: user name and password are edited in one window, a missing user name can be added when saving, warnings about stray spaces, and another account's password is no longer filled in.
- **Site permissions**: location, camera, microphone and others – allow, only this time or block; the icon in the address bar opens a panel with the site's permissions, passwords and data.
- Windows: drag the new-tab blocks next to each other or into their own row – the others resize to fill the space, and the width can be changed by dragging.
- Windows: middle-click or Ctrl + click opens a link in a background tab and loads it right away (can be switched off).
- Android: music has controls in the notification and on the lock screen; the timer rings with the screen off (newer Android versions ask once for the alarm permission). The keyboard no longer pops up on every new tab – tap the address bar.

**Android 0.9.22 · Windows 0.2.36**
- Windows – **«Cut-out» theme redesigned**: the active tab is now set into the top edge of the window – the desktop shows through above it – with square corners, a soft shadow and a full-width accent line. In a maximised window the edge stays whole. Choose it in Settings → Appearance.

**Android 0.9.22 · Windows 0.2.35**
- Windows – The **Converter is now an optional extension** (63 KB) in the [extension store](https://jkdizains.lv/apps/brauzer/extensions/) instead of being built in: install it only if you need it. If you used it in 0.2.34, install it once from the store. Brauzer only runs a Converter file whose checksum it knows.
- Windows – Converter: when a file needs a codec that Windows doesn't have, it names the codec and gives a button to get it from the Microsoft Store, then «Try again»; damaged or empty files are reported as such.

**Android 0.9.22 · Windows 0.2.34**
- Windows – **Converter**: right-click any image, video or audio on a page → «Convert…». Images to JPG, PNG, WebP, ICO, GIF, BMP, TIFF or PDF with quality and size; video and audio to MP4, MP3, M4A, WAV or FLAC with quality, resolution, trimming, no-sound option and the expected size shown up front. Also for files on the computer (Brauzer menu → File tools, several at once) and in the downloads menu. Everything runs on your computer with codecs that Windows already has; it can be turned off as a built-in extension.
- Windows – **Theme colour editor**: a small browser model with lines to every colour – pick colours, choose the tab shape, name it, import / export or start from a template file. New **«Cut-out»** theme with the active tab cut out of the bar.
- Windows – Streams are found by the player's own requests too, so more videos can be downloaded, converted or sent to the TV.

**Android 0.9.22 · Windows 0.2.33**
- Windows – **updates without reinstalling**: the update downloads, then «Restart now» or «After closing» – it installs silently and Brauzer reopens with your tabs. Works from 0.2.33 on (updating to 0.2.33 still uses the installer window once).
- Windows – a **«Stream to TV» button in the corner of the video** (also in embedded players); streams are found even when the address has no .m3u8, links that are really HTML pages are skipped, and the video on the computer pauses once it plays on the TV.

**Android 0.9.22 · Windows 0.2.32**
- Windows – **Stream to TV** (Google TV / Chromecast on the same network): videos from the page or files from the computer. The TV gets the video through Brauzer, with the page's cookies, so it plays even where normal casting fails or stutters. Remote: pause, ±10 s, seek bar, volume, stop.
- Windows – **Sound and video** (page menu): volume up to 600 % with a limiter (no distortion), bass / mid / treble, cinema mode that dims the page around the video. Per tab.
- Windows – **File tools**: checksums (SHA-256 / SHA-1 / MD5 with compare) and a **metadata cleaner** – removes GPS, camera and author data from JPEG / PNG / WebP and author, company and edit traces from Word / Excel / PowerPoint files. Also in the downloads menu.
- Windows – **Clean links**: tracking parameters (utm_, fbclid, gclid, YouTube si…) are removed before a page opens.
- Windows – **Dark mode for pages**: like Windows / the site's own design / all pages (light pages turn dark, images and video stay as they are; exceptions in the page menu).
- Windows – right-click a pinned extension: its settings, hide from toolbar, turn off.

**Android 0.9.22 · Windows 0.2.31**
- Android – **site controls in the address bar**: a badge shows the blocked count and 🍪; tap it to see which domains were blocked, turn the blocker off for the site, see whether the cookie notice was rejected or accepted, stop closing notices on that site, or show the notice again.
- Android – **Settings → Ad blocker → Sites**: a compact list of every site with its blocked ads and cookie notices, «Ads» / «Notices» toggles, delete one or all.
- Android – plain `http://` pages (routers, older sites) now open.

**Android 0.9.21 · Windows 0.2.31**
- **Translator** (Windows and Android): «Translate page», and a translator window – selected text goes in at the top, pick the language, the translation appears below (right-click on Windows, the text selection menu on Android). Uses Google Translate.
- Android – **updates install right in the browser**: the APK downloads into the browser's own folder, Android asks «Update?», and the file is deleted afterwards (no more opening the APK from the notification).
- Windows – **site controls in the address bar**: click the blocked counter to see what was blocked and turn the blocker off for that site; a new 🍪 icon shows whether the cookie notice was rejected or accepted, lets you stop closing notices on that site, or show the notice again.
- Windows – **Settings → Privacy → Sites**: one window with every site's blocked ads, cookie notices and pop-ups, its switches, and delete one or all.

**Android 0.9.20 · Windows 0.2.30**
- **Cookie notices close by themselves again** (on by default): reject buttons on Facebook, Instagram, TikTok and X are recognised, Google and YouTube consent screens work, and a click that came too early is repeated. If a notice offers no way to reject, it is accepted so it goes away (like Brave) – Windows: Settings → Privacy → «If it can't be rejected – accept». Age checks (18+) are never touched.

**Android 0.9.19 · Windows 0.2.29**
- **Reader mode**: finds the article on more sites (cookie and consent pop-ups are ignored, pages without regular paragraphs work), reads aloud in the article's real language, and has a clear «← Back to article» button. On Windows, languages without a Windows voice (e.g. Latvian) are read by a Google online voice – the reader says so.
- Windows – **saved logins** appear right under the username or password field when you click it, instead of popping up when the page loads; incognito windows can use saved passwords (never saving new ones).
- Windows – **bookmarks**: drag links, the address bar lock icon or a tab onto the bookmarks bar; right-click works in every bookmark menu (including the » overflow) with «Change address…»; folders with their own icon show a small ⌄ so they don't look like links.

**Android 0.9.18 · Windows 0.2.28**
- **History sync**: pages visited in the last 30 days now sync between your devices (end-to-end encrypted, never incognito). The history page shows which device each visit came from and has a device filter. Can be turned off in Settings → Sync.
- **Passwords from the same site**: a password saved for `m.example.com` or `example.com` is now offered on `www.example.com` too (picker shows the address it was saved for).
- Windows: a newly paired PC no longer fails every sync until Brauzer is restarted.
- The update button glows three times when it appears, then stays still.

**Android 0.9.17 · Windows 0.2.27**
- **Smoother YouTube on older computers**: the glowing update button no longer redraws the whole window 60 times a second (it used ~15% of a CPU core all the time). New setting «YouTube for older computers (H.264)» makes YouTube use the format the graphics card decodes; on by default on PCs with 4 cores or fewer.
- **Video ads on streaming sites**: the ad skipper never fast-forwards a video longer than 3 minutes and restores sound and speed after the ad, so the real video plays after «Skip». With the ad blocker on, blocked ad requests get an empty "no ad" answer so the player starts the video right away.

**Android 0.9.16 · Windows 0.2.26**
- **Download progress under the menu button**: a thin bar fills as files download (it moves back and forth when the size is unknown) and turns green for a moment when done. On Android the menu also shows the percentage next to «Downloads».
- Windows: quick links come back on a new tab whose link turned into a download.
- Android: a closed tab no longer comes back after the app is restarted by the system.

**Android 0.9.15 · Windows 0.2.25**
- Android: single-image pages open in a centered dark view with zoom and «Download»; the cookie banner rejector is off by default.
- **Quick links** on the new tab: tiles with the pages you use most. Add with «+» or from the ⋯ menu, right-click to edit, move or remove. They can be imported from Brave, Chrome, Edge and other Chromium browsers (your own new-tab shortcuts, or else the most visited sites).
- **Import from another browser at setup**: a new setup step brings over bookmarks, history, passwords and quick links from the browsers it finds.
- **Passwords that can't be read directly** (newer Chrome/Brave/Edge encryption): Brauzer explains why and shows the CSV export steps, with the browser's passwords address ready to copy.
- **Hold to delete** instead of confirmation dialogs: delete buttons fill red while held, a short click only shows a hint. In settings and in store extensions.
- **Single-image pages** (e.g. a photo opened in a pop-up): centered dark view with zoom, «Download» and «Open in new tab», right-click works even if the page blocks it, and the window no longer closes itself when you switch to another app.
- **Taskbar jump list**: «New window» and «New incognito window». Links from other apps now open in the running Brauzer.
- **Chrome Web Store**: «Add to Chrome» works – Brauzer downloads the extension and asks before installing.
- The cookie banner rejector is now off by default; when on, Google and YouTube consent pages are left alone.
- Settings and bookmarks pages adapt to narrow windows.
- Store extensions updated: JSON & Code Formatter 1.1.1, Color Picker 1.1.1, Font Inspector 1.0.2, Page Storage 1.2.0, Form Filler 1.1.1, Page Designer 1.1.0.

**Windows 0.2.24**
- **Screen sizes** (Ctrl+Shift+M): see the open page as a phone (3 widths), tablet, small laptop and large monitor – or desktop + tablet + phone side by side. Each preview is a real browser view with a mobile user agent and touch; scrolling and links can be synced.
- **Layout themes**: six looks in Settings → Appearance, each light and dark – Classic, Rounded tabs, Fluent, Floating cards, Contrast, Minimal. Familiar if you come from another browser; your own themes as JSON files.
- **Eyedropper** for the Color Picker extension: a magnifier over the page, a click picks the exact colour.
- Store extensions updated: JSON & Code Formatter (JSON/CSS/JS/HTML), Form Filler with 10 countries, Page Storage with one-click and per-item delete, new **Page Designer** (your own CSS/JS per site, visual design mode, palette recolouring, CSS export).
- Fix: the new-tab button no longer drops to a second row with wider tab spacing.

**Windows 0.2.23**
- Extension icons are simple by default – the same one-colour style as the rest of the toolbar (other extensions' icons in greyscale). Prefer colour? Turn on «Colourful extension icons» in the extension settings.

**Windows 0.2.22**
- Updates always install the newest version: Brauzer checks GitHub again right before downloading (and when you open the update notice), so it no longer installs the version found hours earlier and then asks again.

**Android 0.9.14 · Windows 0.2.21**
- Windows: the update button no longer blinks – it's a green arrow with a soft, slowly "breathing" green glow: easy to notice, not distracting.
- Android: Brauzer is recognised on jkdizains.lv (only there), so the site no longer suggests trying Brauzer and offers the Windows version instead.

**Windows 0.2.20**
- **Downloaded extensions**: when you download a `.zip`/`.crx` extension, Brauzer offers to add it (and the downloads list has «Add as extension»). Extensions from other sites get a clear warning; an existing one is replaced, not duplicated.
- New install panel in Brauzer's own style, opening at the extensions button: icon, name, version, description and source – also for the extension store.

**Windows 0.2.19**
- **Extension store**: [jkdizains.lv/apps/brauzer/extensions](https://jkdizains.lv/apps/brauzer/extensions/) – install with one click (Brauzer always asks first and checks the file's SHA-256). First tools: JSON Viewer, Color Picker, Font Inspector, Page Storage (cookies/localStorage), Form Filler. They work only on your computer.
- **YouTube download button** next to Like/Dislike (built-in extension, can be switched off): it lights up and pulses when the video can be downloaded; if YouTube blocks it, a download service opens instead. **MP3** option for music (with artist/title tag).
- Bookmarks bar: **»** menu for bookmarks that don't fit, drag to reorder, missing site icons are fetched from the site itself and kept, colored or gray icons.
- **Your own icon for any bookmark** (SVG or simpleicons.org), middle-click opens bookmarks from menus in a background tab, option to open bookmarks in a new tab.
- Deleting a folder keeps its bookmarks in the folder's place; red **«Delete folder with all contents»**.
- Internal pages and menu check marks have their own icon color (light gray by default).

**Windows 0.2.18**
- **Installer**: `Brauzer_<version>_windows-setup_<date>.exe` installs Brauzer into `Program Files\JKapps\Brauzer` with a Start menu (and optional desktop) shortcut and a normal uninstall; the portable `.exe` is still available.
- The installed version updates itself with the new installer; Brauzer now has its own program icon.

**Android 0.9.13 · Windows 0.2.17**
- **Ukrainian language** on phone and PC.
- **Gentler update notice**: a small bubble by the update button instead of a window (once per version), then only a softly pulsing button. If you skipped one update and another comes out, the bubble tells you once more.
- Phone: the update dot no longer disappears after changing the language or theme.

**Android 0.9.12 · Windows 0.2.16**
- **YouTube download on Windows without any service**: pick the quality (144p–2160p or audio only); video and sound are joined into one MP4 without re-encoding.
- **URLguard built in** (Windows): warns about scam links and fake login pages; updates itself from GitHub.
- Video ads: «Skip» is now pressed with a real click/tap.
- Download services: add your own, rate them with 👍/👎 in the address bar and hide the ones that don't work.
- Tab close button appears smoothly over a fading background, so long titles no longer cover it.
- Windows: option to give every window its own taskbar icon; links to the website and GitHub in About.

**Android 0.9.11 · Windows 0.2.14**
- **Windows version**: tabs with colour groups and split view, bookmarks bar, history, passwords (Windows DPAPI), downloads, extensions, task manager, reader mode, import from Chrome, Edge, Opera, Brave and Firefox.
- **Sync between phone and PC**: bookmarks, passwords, hidden elements, open tabs and history (last 30 days, with a device filter), end-to-end encrypted (AES-256-GCM) – the server only stores data it cannot read. Pair devices with a QR code; the device manager shows each device and can disconnect it.
- **Send to device**: links you send from the phone wait in the PC's address bar (and the other way round) – no notifications. The page open on your other device shows up when you click the address bar.
- **Video download**: on YouTube, Vimeo, TikTok, Instagram and other sites a download button opens the video in cobalt.tools (or another service you choose). The Windows app now also finds audio/video files and HLS streams itself.
- **Video ads**: muted, skipped to the end and «Skip» is clicked for you; the real YouTube video is no longer skipped by mistake.
- Bookmark suggestions by title in the address bar; bookmark folders with their own icons (your own SVG or a search on simpleicons.org).
- Cookie banner and pop-up closer exceptions per site.
- Phone: swipe the address bar to switch tabs with a card preview; logo instead of a grey screen while a page loads.
- Windows: update check (once a dialog, then a pulsing icon in the toolbar).

**0.6.0**
- 10 languages: English, Latvian, Lithuanian, Estonian, Ukrainian, Russian, Polish, German, Swedish and Norwegian. The app follows the system language; you can change it in Settings → Language.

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
- New tab page with weather, links, tasks, random wheel, music, timer and news about your interests.

**Privacy and blocking**
- Built-in ad and tracker blocker with filter lists.
- Hide any element by tapping it.
- Pop-up and overlay closer.
- Cookie and privacy notices are accepted automatically (on Windows you can choose to reject them).

**Reading**
- Reader mode with adjustable text size.
- Text to speech with a paragraph highlight and speed control.
- Read later, available offline.

**Watching and saving**
- Page watchers check in the background and notify you about changes.
- Media and HLS (.m3u8) downloader, which saves MP4.
- Large files download in parts over several connections (Windows).

**Slow or expensive internet**
- Lean and minimal modes.
- Per-site data statistics.
- A monthly mobile-data limit that takes care of itself.

**Second space**

There is more than one room here. It has its own history, passwords and tabs. Nothing in the first one tells you it exists. If you need it, you will know how to get in.

## Extensions
Ready-made extensions: **[jkdizains.lv/apps/brauzer/extensions](https://jkdizains.lv/apps/brauzer/extensions/)** – one-click install in Brauzer for Windows, or a `.zip` for Chrome / Edge.

Making your own: See [extensions/README.md](extensions/README.md). An extension is a `.zip` with a `manifest.json` and content scripts. You install it from the device, and it shows its permissions before installing.

## Windows
Download `Brauzer_<version>_windows-setup_<date>.exe` from [Releases](https://github.com/Jazekss/Brauzer/releases/latest) and run it – it installs into `Program Files\JKapps\Brauzer` (uninstall in Settings → Apps). Or take the portable `Brauzer_<version>_windows_<date>.exe`, which installs nothing. It needs the WebView2 runtime, which comes with Windows 10/11. Data lives in `%LOCALAPPDATA%\JKapps\Brauzer`.

### Importing passwords from Chrome, Brave or Edge
Brauzer imports bookmarks and history from other browsers directly. With passwords it depends on the browser. Newer Chromium browsers encrypt saved passwords with a key that only the browser itself can use ("app-bound encryption"). This protects against malware that steals passwords, so no other program can read them directly, including Brauzer. Brauzer then says how many passwords it could not read and shows the steps:
1. In the other browser open the passwords page (e.g. `brave://password-manager/settings`, `chrome://password-manager/settings`, `edge://settings/passwords`).
2. Next to «Export passwords» choose «Download file».
3. In Brauzer choose «Choose CSV file…» (or Settings → Passwords → Import from CSV).
4. Delete the CSV file afterwards: it holds the passwords in plain text. Brauzer offers to do this.

Firefox passwords are moved the same way (Firefox → Passwords → ⋯ → Export).

## Build
Windows (.NET 8 SDK):

```
dotnet publish windows/Brauzer/Brauzer.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

Android requirements:
- Android Studio toolchain: AGP 9, Gradle 9, JDK 21.
- minSdk 29, targetSdk 36.

```
./gradlew assembleRelease
```

---
Made by Jazekss.
