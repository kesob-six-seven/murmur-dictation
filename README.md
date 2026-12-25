<div align="center">

<img src="docs/images/hero.png" alt="Murmur's dictation screen with the recording waveform" width="900">

**An open-source alternative to Wispr Flow for Windows.**<br>
Hold to dictate in any app, using your own Groq or OpenAI key.

[![Latest release](https://img.shields.io/github/v/release/kesob-six-seven/murmur-dictation?color=8b7cf6)](https://github.com/kesob-six-seven/murmur-dictation/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue)](LICENSE)
![Platform: Windows x64 and Arm64](https://img.shields.io/badge/Windows-x64%20%7C%20Arm64-0078d4)
![.NET 10](https://img.shields.io/badge/.NET-10-512bd4)

### [⬇ Download for Intel / AMD](https://github.com/kesob-six-seven/murmur-dictation/releases/latest/download/Murmur-x64.exe) &nbsp;·&nbsp; [⬇ Download for Windows on Arm](https://github.com/kesob-six-seven/murmur-dictation/releases/latest/download/Murmur-arm64.exe)

[Releases and checksums](https://github.com/kesob-six-seven/murmur-dictation/releases/latest)

</div>

> [!NOTE]
> You’ll need an internet connection and your own Groq or OpenAI API key. Murmur sends audio directly to your chosen provider for transcription. Provider limits and charges may apply. Corrections, snippets, and formatting run on your PC.

## Mac (untested beta)

Nobody has tried this build on a real Mac yet, so the microphone, shortcut and auto-paste may not work.

[⬇ Download for Mac](https://github.com/kesob-six-seven/murmur-dictation/releases/download/v0.4.7/Murmur-macOS.zip) · macOS 13 or later, Apple silicon and Intel

The Mac app is **not notarized by Apple**, so macOS warns you the first time:

1. Unzip the download and move **Murmur** to Applications.
2. Open it once. When macOS blocks it, go to **System Settings → Privacy & Security** and choose **Open Anyway**.
3. Allow **Microphone** access when asked. For auto-paste, also allow Murmur under **Accessibility**.

The default shortcut is **Control + Option + Space**. Because the app has no paid signature, you may need to allow these permissions again after an update.

## Features

| | |
|---|---|
| 🎙️ **Dictate anywhere** | Press or hold a shortcut, speak, and the text is pasted into your app |
| ⌨️ **Your shortcut** | 24 presets, or record your own |
| 📖 **Dictionary** | Teach Murmur how to spell names and terms |
| ✂️ **Snippets** | Turn a spoken phrase into reusable text |
| ✍️ **Writing styles** | Original, Clean or Notes, formatted on your PC |
| 📊 **Usage tracking** | See estimated Groq audio minutes left and set a monthly budget |
| 🔒 **Encrypted locally** | Keys, settings and history use Windows data protection |

## Screenshots

| Writing styles | Shortcuts |
|:---:|:---:|
| ![Writing style selector](docs/images/styles.png) | ![Shortcut editor](docs/images/shortcuts.png) |
| **History** | **Snippets** |
| ![Searchable dictation history](docs/images/history.png) | ![Saved snippets](docs/images/snippets.png) |

<p align="center"><img src="docs/images/settings.png" alt="Settings screen" width="640"></p>

## Quick start

1. Download **Murmur-x64.exe** (Intel or AMD) or **Murmur-arm64.exe** (Windows on Arm) and open it.
2. Select **Set up dictation**, paste a [Groq](https://console.groq.com/keys) or [OpenAI](https://platform.openai.com/api-keys) key, then choose **Save and use**.
3. Click into any text field, press **Ctrl + Alt + Space**, speak, and press it again.

<details>
<summary><b>Full setup guide</b></summary>

1. Download and open **Murmur-x64.exe** for an Intel or AMD PC or **Murmur-arm64.exe** for Windows on Arm. Both are unsigned standalone builds with the .NET runtime included. To update, quit Murmur from the tray before replacing the executable. Your profile stays in place.
2. Select **Set up dictation**. Choose [Groq](https://console.groq.com/keys) or [OpenAI](https://platform.openai.com/api-keys), then paste a key from that provider. **Test key** checks access to the selected model without sending audio. It requires permission to read model details. Choose **Save and use** to make that provider active.
3. In **Settings**, use **Microphone → Test** for a local input check. The test ends after 20 seconds. Select the correct input if necessary.
4. Put the cursor in a text field and press **Ctrl + Alt + Space**. Speak, then press the same shortcut again. Murmur transcribes your recording, copies the result and sends Ctrl + V if the original window is still active. **Esc** cancels when Windows allows the shortcut. You can also cancel from the main window.
5. Turn on **Hold to talk** under the mic or in **Settings**. Hold your shortcut while you speak, then release the main key to transcribe. For **Shift + →**, you can let go of Shift while keeping → down. Murmur ignores repeats and briefly checks that the key stays up before finishing. **Esc** cancels without transcribing. Release the key before starting another recording.
6. In the main window, press and hold **Hold to dictate** with the mouse, or focus the button and hold **Space** or **Enter**. Release to finish, even if the pointer has moved off the button. With hold mode off, click **Start dictation**, then **Finish dictation**. Either way the button copies the result. Use **Ctrl + V** where you want it. You can also copy a saved transcript from **History**.

</details>

<details>
<summary><b>Tray, hold mode and startup</b></summary>

<img src="docs/images/recording.png" alt="The waveform shown while recording" width="100" height="40">

You can start another dictation with the shortcut while a previous clip is transcribing. Murmur processes finished clips in order. Esc cancels the active recording. If only transcription is in progress, Esc cancels the current request and discards queued clips.

Minimize to keep the shortcut active in the tray. While you dictate outside Murmur, the waveform appears as the microphone opens and moves when audio arrives. It lets clicks pass through and disappears when recording stops. Silent recordings and brief taps are discarded locally. There are no follow-up popups. Check **Dictation** for microphone or provider errors.

With hold mode enabled, Murmur listens for Windows keyboard events even in the tray. It filters those events to the shortcut's main key or the key being held. This lets it catch fast releases and recover missed Windows hotkey notifications. Murmur also checks the registered key every 20 ms. If the main key lands first, you have 200 ms to complete the exact combination while holding it. These checks run locally and do not store keystrokes. The microphone opens only when you start dictation or a microphone test.

Click the tray icon to reopen. Closing the main window quits Murmur. Use the provider control at the bottom left to change the active model.

To start in the tray at sign-in, create a Windows shortcut to the executable, append ` --tray` after the quoted path in **Target**, and place that shortcut in your user Startup folder (`shell:startup`). Remove the shortcut to turn off automatic startup. Launching the executable normally reopens the window.

</details>

## Choose your shortcut

In **Settings → Global shortcut**, click the displayed keys. Press the combination you want or choose one of 24 presets, then select **Save shortcut**. The presets include F4 through F11, Ctrl + Space, Shift + → and several combinations with F9. **Esc** stops listening for a combination, **Cancel** discards the edit and **Use default** selects Ctrl + Alt + Space.

Use one main key with any combination of Ctrl, Alt, Shift and Win. Single keys work too, including F8, F9 and F10. A single letter will trigger dictation when you type that letter in another app. Windows can reserve shortcuts or assign them to other apps. If registration fails, your previous binding stays in place. Esc cancels dictation and Ctrl + V is reserved for pasting.

## Personalize your text

- Open the writing style selector beside the microphone on **Dictation**. Edit the sample to preview all three styles, then select one for future dictations. **Original** keeps the provider’s wording. **Clean** removes punctuated opening fillers and capitalizes sentence starts. Spoken commands such as “new line” and “new paragraph” need a preceding comma in the transcript so ordinary phrases keep their wording. **Notes** also splits sentences and semicolons into bullets and recognizes “next point” after a comma. These are local formatting rules and use no additional API calls. They can split abbreviations and may leave already polished text unchanged.
- In **Dictionary → Add correction**, enter a phrase that is often misheard and its preferred spelling. **Spelling hints** opens the vocabulary list from earlier versions. Only that hint list goes to the transcription provider with your audio.
- Under **Snippets**, enter a spoken trigger and replacement text. For instance, “my signature” can expand into a multi-line sign-off. Say the trigger by itself to insert your saved text exactly.
- After adding an entry, choose **Try a phrase** to preview the result without uploading anything. Corrections and snippets apply across all styles. They match whole phrases without case sensitivity, prefer the longest match, and don’t expand recursively. Expanded text goes to the clipboard and optionally to your active app and local history.

## More details

<details>
<summary><b>What you can adjust</b></summary>

- **Settings** offers hold-to-talk, keyboard shortcut alternatives, clipboard-only output, optional English filler removal and spoken line breaks, microphone input, language, history and tray preferences.
- **Dictation → Groq audio** estimates minutes left over the last hour and last 24 hours. Purple shows remaining time. As each dictation ages out, the bar refills automatically. The defaults follow [Groq’s free Whisper limits](https://console.groq.com/docs/rate-limits) of 30 minutes per hour and 120 minutes per day. Use **Edit limits** to match [your Groq plan](https://console.groq.com/settings/limits).
- Murmur counts successful Groq dictations across both Whisper models and all keys on this PC. Other apps, devices and team members can affect your actual allowance. Editing the limits changes only the estimates. On upgrade, Murmur uses recent saved history where available. It then tracks completion times and durations separately, even with history off, and drops expired entries on the next profile save.
- **Usage** shows remaining requests when supplied in a transcription response. The count expires at the reported reset time or after five minutes if no time is supplied. A dash means no current count is available. Other apps and people using the account can change it. See the [Groq limits guide](https://console.groq.com/docs/rate-limits) and [OpenAI limits guide](https://developers.openai.com/api/docs/guides/rate-limits).
- **Set a budget** tracks minutes remaining for each provider on this PC over the current calendar month. Only successful requests count toward local totals. Changing the key keeps these totals and clears the old key’s rate limits. This optional budget does not stop requests. Billing credits, minimum charges and other quotas are separate. Check the provider dashboard for those.
- Groq supports [Whisper Large v3 Turbo and Whisper Large v3](https://console.groq.com/docs/speech-to-text). OpenAI uses [GPT Transcribe](https://developers.openai.com/api/docs/guides/speech-to-text). Provider access and charges depend on your account.

</details>

<details>
<summary><b>Data, privacy and limits</b></summary>

When recording begins, Murmur may send a HEAD request to the selected provider to open the connection early. The provider can see your IP address and request timing even if you cancel. This request contains no API key, audio or dictionary entries. Murmur trims nearly silent edges before uploading a completed dictation, keeping 200 ms of padding on either side and all pauses within speech.

Audio is captured in memory as a 16 kHz mono WAV. A dictation finishes and uploads automatically at 12 minutes. Cancel before finishing to discard the recording locally. Canceling an upload cannot recall data already received by the provider. A failed upload requires recording again. Murmur has no separate transcription server.

Murmur uses Windows data protection for the current account to encrypt API keys, settings, local usage and saved transcripts in `%LOCALAPPDATA%\Murmur\profile.dat`. **Save dictation history** keeps the latest 100 transcripts. Switching it off clears saved history after confirmation and leaves only the latest new result in memory until you quit. Copied text is also available to Windows clipboard history or sync if you enabled those features.

Auto-paste checks the foreground window, not individual text fields. Keep the intended field focused while transcribing. Some apps block simulated paste or require higher privileges. Use the clipboard instead. The shortcut works only while Murmur is running. Starting at sign-in is optional.

</details>

<details>
<summary><b>Build and verify</b></summary>

On Windows, install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and run these commands in PowerShell.

```powershell
git clone https://github.com/kesob-six-seven/murmur-dictation.git
Set-Location murmur-dictation
.\build.ps1
```

The first build needs internet access to restore the Windows runtime packs. Add `-TestOnly` to stop before publishing or `-StageOnly` to put a tested build in `.build\release` while the existing app is running. The script also supports a local SDK under `.build\dotnet` and an offline package cache under `.build\nuget` with `-Offline`.

The test harness uses synthetic PCM, in-memory HTTP responses, a simulated destination, an isolated encrypted profile and off-screen WPF rendering. It does not need a provider key or microphone access. The Windows registration test briefly registers Ctrl + Alt + Shift with F21, F22 and F23 on hidden test windows. The build checks the executable machine type and writes both binaries and SHA-256 checksums to `dist`.

Run `dotnet run --project tests -c Release -- --shortcut-probe` to try **Shift + ↓** against a hidden listener without opening the microphone. The test window shows how many presses and releases arrived and closes automatically after two minutes.

The standalone builds use uncompressed assemblies to reduce private memory usage. On Windows on Arm, Murmur also uses software rendering. Compare the default WPF renderer against software rendering on the same machine with `dotnet run --project tests -c Release -- --memory-probe` and `dotnet run --project tests -c Release -- --memory-probe --software`. The probe uses an empty profile and reports process memory at startup, after repeated navigation, and after hiding the window.

For a live check, test the microphone, dictate one short sentence into a blank text file, confirm it appears once, and inspect **Usage**. This sends the recording to your selected provider and may incur a charge.

</details>

## License

Murmur is distributed under the [MIT License](LICENSE). See [third-party notices](THIRD-PARTY-NOTICES.txt) for the bundled .NET runtime. Murmur is an independent project and is unaffiliated with Wispr Flow.
