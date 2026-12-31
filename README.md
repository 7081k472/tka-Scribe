<p align="center"><img src="Source/src/assets/tka-Scribe-classic.svg" width="96" alt="tka-Scribe logo"></p>

<h1 align="center">tka-Scribe</h1>

<p align="center"><b>Transcribe conversations. Summarize meetings. Dictate anywhere. Right on your own Windows PC.</b><br>
No cloud, no account, no subscription: audio, text and images never leave the computer.</p>

<p align="center">
<a href="../../releases/latest"><b>⬇ Download the latest version</b></a> ·
<a href="#what-it-does">What it does</a> ·
<a href="#getting-started">Getting started</a> ·
<a href="#the-extended-view">Extended view</a> ·
<a href="#how-a-meeting-works">How a meeting works</a> ·
<a href="#dictation-anywhere">Dictation</a> ·
<a href="#build-from-source">Build from source</a>
</p>

<p align="center"><img src="Source/src/assets/manual/images/main-simple-light.png" width="760" alt="tka-Scribe in the Simple view: start, two sources, the live transcript"></p>

<p align="center"><sub>The <b>Simple</b> view: press Start, and tka-Scribe writes down what is said on your microphone and on the computer. Everything else is out of the way.</sub></p>

## Why “Scribe”?

A scribe is a person who writes for others: in earlier times scribes copied texts, kept records, wrote letters and took down what was said at councils and courts. tka-Scribe does this job on your computer. It writes the transcript of a meeting, summarizes it as it goes and translates it into a second language. With dictation it takes down what you say in any program, cleans it up and turns it into an e-mail or a short message in your style. Like a good scribe it stays discreet: everything is written locally, and nothing leaves your computer.

## What it does

| | |
|---|---|
| **Meetings** | A live transcript of your microphone and of everything the computer plays (Teams, Zoom, Webex, videos), both sources at once, paragraph by paragraph with time, source and speaker. |
| **Meeting Summary** | A local language model writes a running summary at the interval you choose, taking the earlier course of the meeting into account, in the meeting's language or a fixed one, following your own instructions (“bullet points only”, “open questions only”). |
| **Translation** | A second column shows every finished block translated into a language you choose (English, German and ten more), offline with TranslateGemma. |
| **Speakers** | Paragraphs are labelled Speaker 1, 2, 3 … on both channels; after Stop all voices are compared again. Name a speaker once and the voice is recognised in later meetings, only after you confirm it. |
| **Dictation** | Press <kbd>Ctrl+Space</kbd> in any program, speak, and the text appears at the cursor, as spoken or rewritten by a prompt (“polite e-mail”, “short Teams message”, “in my style”). |
| **Files** | Transcribe recordings and videos you already have (MP3, WAV, M4A, MP4, MKV, MOV …), with speakers and an optional summary. |
| **Screens** | Optionally records images of a shared display while you talk; text on slides is recognised and can feed the summary. Notes, numbers and screenshots can be added to the transcript at the moment they matter. |
| **Search** | One search over all saved meetings (magnifier or <kbd>Ctrl+F</kbd>): transcripts, translations, summaries, screen text and topics, with the passages marked. |
| **Glossary** | Your own names and terms: dictations, meetings and files spell them your way. One switch turns it off. |
| **Models** | Parakeet, Nemotron, Whisper, Qwen3-ASR, Cohere Transcribe 2 and 2 Nano, TinyASR (74 languages in small packages, only the chosen ones are downloaded) for speech; Qwen3.5/3.6 and Ternary Bonsai for summaries and prompts. All run locally; the app chooses between CPU and graphics card (Vulkan) by itself. |

The interface, the manual and the built-in help assistant (*Scribe Helper*) are available in English and German. It starts in the **Simple** view (transcribe and translate, nothing else); the **Extended** view adds everything else (see [below](#the-extended-view)). Colour schemes A · Orange/Blue, B · Black/Grey and C · Teal/Amber, each light, dark or following Windows. Two window layouts: **Mosaic** with cards, or **Sheet** with a sidebar and one page.

## The Extended view

Click **Extended** at the top right when you need more than the transcript. The window then adds the running **Meeting Summary** with its options (on/off, language, interval, rebuild), the choice of summary model, screen images of a shared display, a topic suffix for the meeting folder, speaker names in the transcript and **Additional information**, where notes, numbers and screenshots join the transcript at the moment they matter. **Simple** at the top right brings back the plain view.

<p align="center"><img src="Source/src/assets/manual/images/main-light.png" width="760" alt="tka-Scribe in the Extended view with transcript and summary"></p>

<table>
<tr>
<td width="50%"><img src="Source/src/assets/manual/images/main-simple-translation.png" alt="Translation column"><br><sub>Simple view: original and translation side by side</sub></td>
<td width="50%"><img src="Source/src/assets/manual/images/main-dark.png" alt="Extended view, dark"><br><sub>The Extended view in dark mode</sub></td>
</tr>
<tr>
<td><img src="Source/src/assets/manual/images/models-settings.png" alt="Model settings"><br><sub>Settings › Models: download, pause, delete</sub></td>
<td><img src="Source/src/assets/manual/images/model-menu-light.png" alt="Model menu"><br><sub>Choosing a transcription model</sub></td>
</tr>
<tr>
<td><img src="Source/src/assets/manual/images/dictation-menu.png" alt="Dictation prompts"><br><sub>Dictation: choose a prompt by click or number</sub></td>
<td><img src="Source/src/assets/manual/images/helper-chat.png" alt="Scribe Helper"><br><sub>Scribe Helper answers questions about the app</sub></td>
</tr>
<tr>
<td><img src="Source/src/assets/manual/images/settings.png" alt="Settings"><br><sub>Settings: every option shows its default</sub></td>
<td><img src="Source/src/assets/manual/images/update-window.png" alt="Update window"><br><sub>Updates install with one click</sub></td>
</tr>
</table>

<p align="center"><img src="Source/src/assets/manual/images/main-sheet-light.png" width="760" alt="The window layout Sheet: sidebar on the left, one page beside it"><br><sub>The window layout <b>Sheet</b>: a sidebar and one page (Settings › General › Window layout)</sub></p>

## Getting started

Every [release](../../releases/latest) offers two downloads; both contain the same program and update themselves.

- **Installer** (`tka-Scribe-v<version>-Setup-x64.exe`, recommended): Setup in English or German; installs to `C:\Program Files\tka-Scribe` (Windows asks once for administrator rights) with a Start menu entry (optionally a desktop icon). Your settings, glossary, recordings and models are kept in `%LOCALAPPDATA%\tka-Scribe`. Updates from within the app download and run the new installer. Uninstall it in Windows Settings › Apps; your data stays. If tka-Scribe is running, Setup asks you to exit it first.
- **Portable** (`tka-Scribe-v<version>-Portable-x64.zip`): extract it completely into a writable folder and start `Portable/tka-Scribe.exe`. Nothing is installed; the folder can be moved or copied to a USB drive later.

Then:

1. **First start:** the app offers the default models (about 4.5 GB from Hugging Face, every file checked by SHA-256). For the transcription you choose Parakeet Ultra or the very small TinyASR, which loads only the languages you pick. Click **Download now**; the app can be used meanwhile. Further models can be downloaded at any time in Settings › Models.
2. **Choose the sources:** **Microphone** for your voice, **Computer audio** for everyone you hear through the computer. Keep *Windows default device* or pick a device.
3. **Record:** click **Start recording**. The very first time, the app loads the models and measures the speed of this PC once; this can take a few minutes.
4. **Stop:** click **Stop** and wait until the status line shows “Ready”. Transcript, MP3, summary and translation are in one folder, named with date, time and your topic.

The complete manual (English and German, with many screenshots) opens with the logo in the app and is in the `Manual` folder of the ZIP.

**Requirements:** Windows 11 x64, 8 GB RAM (16 GB or more for the largest summary models), about 6 GB of free disk space for the default models. A graphics card is optional and used automatically.

> **Windows SmartScreen:** installer and program are not code-signed yet, so Windows may show *“Windows protected your PC”* once. Click **More info → Run anyway**. GitHub shows the SHA-256 checksum of every download in the release's file list.

## How a meeting works

<p align="center"><img src="Source/src/assets/manual/images/diagram-meeting.png" width="720" alt="From sound to text"></p>

Start, let it run, read afterwards: you do not have to take notes. For example, you join a video conference about quarterly planning in which slides are shown. You enter “Quarterly planning” as the topic, keep microphone and computer audio ticked, click the monitor symbol of the display that shows the slides and press **Start recording**. During the call you read the running summary on the left: what was decided and what is still open. Afterwards the folder holds the recording, the transcript, the summary and a video of the slides shown. Nothing was uploaded anywhere.

- **Accuracy:** with the Parakeet models a quick choice *Fast · Balanced · Accurate* decides how carefully finished paragraphs are transcribed. Level adjustment and loudspeaker echo removal are on by default; the saved audio is never changed.
- **Calls:** when Teams, Zoom, Webex, Slack, Skype or GoTo Meeting starts using the microphone, a small notice offers to start recording, and to stop when the call ends. Nothing starts by itself. Please let the other participants know that you record.
- **Robust:** the PC stays awake while recording, a notice appears when no transcript arrives, and after a crash the app starts again and records on; long meetings are saved in parts (every 30 minutes by default), and unfinished parts are recovered on the next start.

## Dictation anywhere

<p align="center"><img src="Source/src/assets/manual/images/diagram-dictation.png" width="720" alt="A dictation"></p>

Press <kbd>Ctrl+Space</kbd>, speak, press it again (or hold the keys while speaking). A small window at the bottom of the screen shows the level and the text as you speak; the result is pasted where the cursor is and the clipboard gets its former content back. With <kbd>Ctrl+Alt+Space</kbd> or ✎ you pick a prompt first, and the local summary model rewrites the text, for example as a polite e-mail or in your own writing style (greeting, tone, sentence length, emojis). Hesitation sounds such as “uh” and “hm” are removed, glossary terms are kept, and every dictation is saved in the Dictation History where you can play it, copy it again or rewrite it with another prompt.

## Privacy

Transcription, summaries, translation, speaker recognition and text recognition in images run on your PC. The internet is used only to download the models you choose and to ask GitHub whether a newer version exists (when you click Check for updates, or once a day if you switch that on in Settings › General). No audio, text, images or usage data are sent anywhere, and there is no telemetry.

## Updates

**Check for updates** beside the version number asks GitHub for the latest release. A newer version is shown with its changes and installed with one click: the app downloads the Portable ZIP of that release, checks it against the SHA-256 checksum GitHub publishes (a code-signed version also checks that the new files are signed by the same publisher), and replaces only the program folder. Settings, glossary, voice profiles, recordings and models stay untouched. This works the same for the installed and the portable version.

## Build from source

Windows 11 x64 and PowerShell 7. All tools are downloaded as pinned versions and checked against `Source/dependencies.lock.json`; nothing is installed system-wide.

```powershell
cd Source
./scripts/bootstrap.ps1 -Download                          # .NET SDK, native runtimes, OCR models
./scripts/download-model.ps1 -Download -Model parakeet-ultra
./scripts/build-app.ps1 -Destination ..\Portable           # builds, tests and assembles the portable app
```

| Folder | Content |
|---|---|
| `Source/src` | the .NET 10 WPF application (`TkaScribe.csproj`); the app runs its own tests with `tka-Scribe.exe --test` and `--ui-test` |
| `Source/launcher` | the small portable starter `tka-Scribe.exe` |
| `Source/native` | build files and licence notices of the native speech runtimes |
| `Source/installer` | the Inno Setup script of the installer |
| `Source/scripts` | build, model download, icon and manual scripts |
| `Source/ci` | the GitHub build of a release (`.github/workflows/release.yml`): pinned extra tools, build and packaging scripts, SignPath artifact configurations |
| `Source/models` | model descriptions with pinned download addresses and checksums (no weights) |
| `Source/design` | the colour and geometry tokens of the user interface |

## Licence

The source code is under the [MIT licence](LICENSE). Models and bundled third-party runtimes keep their own licences (Apache-2.0, MIT, CC-BY-4.0, Gemma Terms of Use, GPL-3.0 for FFmpeg and others); see [Source/DEPENDENCIES.md](Source/DEPENDENCIES.md).
