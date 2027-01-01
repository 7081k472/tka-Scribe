"""English pages of the manual (since 0.15.6.3 one page per topic). make-manual.py reads TEXT and PAGES of this file and of manual-de.py.
Both files have the same pages, ids and pictures in the same order: every change here needs the same change there.
Markup: see the head of make-manual.py. [[fig name | caption]] and [[wide name | caption]] insert a picture."""

TEXT = dict(lang='en', title='Manual', search='Search the manual', contents='Contents', show='Show contents', hide='Hide contents',
            hits='Results', none='Nothing found. Try another word.', back='Back', next='Next',
            foot='Offline document without external fonts or scripts. All pictures show this version with example text.')

PAGES = r'''
<article class="page" id="overview" data-group="First Steps" data-nav="Overview">
<h1>What would you like to do?</h1>
<p class="lead">tka-Scribe writes down meetings, summarizes them and takes dictation in any program. Everything runs on your computer.</p>
<div class="tasks">
<a href="#recording"><strong>Record a meeting</strong><span>Get a transcript, a summary and a translation</span></a>
<a href="#dictation"><strong>Dictate anywhere</strong><span>Press a shortcut, speak, the text appears at the cursor</span></a>
<a href="#transcribe"><strong>Transcribe a file</strong><span>Turn an existing recording or video into text</span></a>
<a href="#files"><strong>Find something again</strong><span>Search all meetings, open folders and files</span></a>
</div>
<p>New here? The <a href="#start">quick start</a> takes you to your first recording in four steps.</p>
<h2 id="overview-often">Often looked up</h2>
<ul class="links">
<li><a href="#faq-no-text">No text appears</a></li>
<li><a href="#faq-audio">Computer audio is missing</a></li>
<li><a href="#recording-new">Start a new meeting</a></li>
<li><a href="#faq-english">Everything is in English</a></li>
<li><a href="#faq-gone">The app has disappeared</a></li>
<li><a href="#shortcuts">All keyboard shortcuts</a></li>
<li><a href="#models">Which model is the right one?</a></li>
<li><a href="#files-folders">Where are my files?</a></li>
</ul>
<h2 id="overview-flow">How it fits together</h2>
[[wide diagram-meeting.png | From sound to text. Summary and translation are optional.]]
</article>

<article class="page" id="start" data-group="First Steps" data-nav="Quick start">
<h1>Your first recording in four steps</h1>
<p class="lead">The app does not need to be installed. A folder you can write to is enough.</p>
<div class="two"><div>
<ol class="steps">
<li><strong>Unpack</strong>Extract the ZIP completely, for example to <code>C:\Tools\tka-Scribe</code>.</li>
<li><strong>Start</strong>Open <code>tka-Scribe.exe</code> in the folder <code>Portable</code>. If the models are missing, the app offers to download them.</li>
<li><strong>Check the sources</strong><b>Microphone</b> records your voice, <b>Computer audio</b> everyone you hear through the computer. Both are ticked.</li>
<li><strong>Start recording</strong>Say a sentence. It appears in the transcript after a short moment. <b>Stop</b> ends the recording and saves it.</li>
</ol></div>
[[fig main-simple-light.png | The app after the first start.]]</div>
<div class="box"><p><b>The first start takes longer.</b> The app loads the models and measures once whether the processor or the graphics card is faster. This can take a few minutes.</p></div>
<h2 id="start-more">More</h2>
<details><summary>Would you rather install it?</summary><div><p>GitHub offers an installer. It installs the app to <code>C:\Program Files\tka-Scribe</code>; Windows asks once for administrator rights. Settings and recordings are then kept in <code>%LOCALAPPDATA%\tka-Scribe</code>.</p></div></details>
<details><summary>What is downloaded on the first start?</summary><div><p>The downloads from GitHub contain only the program. The app asks whether you want Parakeet Ultra or the very small TinyASR for the transcript and downloads the models once. With the default models that is 4.5 GB. You can use the app meanwhile.</p>
[[fig model-setup.png | The choice on the first start.]]</div></details>
<details><summary>Which computer do I need?</summary><div><p>Windows 11 (x64) and several GB of free disk space for the models. A graphics card is not required but makes many things faster.</p></div></details>
<details><summary>Change the language of the program</summary><div><p>A new copy starts in German on a German Windows, otherwise in English. To switch: <b>Settings › General › Program language</b>.</p></div></details>
</article>

<article class="page" id="window" data-group="First Steps" data-nav="The window">
<h1>The window at a glance</h1>
<p class="lead">Point to a number in the picture or in the list to find the matching area.</p>
<div class="shot">[[img main-light.png | The main window in the Extended view with numbered areas]]
<button class="pin" data-n="1" style="left:62.5%;top:4.3%">1</button><button class="pin" data-n="2" style="left:85.2%;top:9%">2</button><button class="pin" data-n="3" style="left:32%;top:14%">3</button><button class="pin" data-n="4" style="left:32%;top:25.8%">4</button><button class="pin" data-n="5" style="left:67.4%;top:29.6%">5</button><button class="pin" data-n="6" style="left:.8%;top:25.8%">6</button><button class="pin" data-n="7" style="left:32%;top:69.9%">7</button><button class="pin" data-n="8" style="left:.8%;top:86.8%">8</button></div>
<ol class="legend">
<li data-n="1"><strong>Header</strong> Switch the view, folder, search, files, settings, exit. The logo on the left opens this manual</li>
<li data-n="2"><strong>Recording</strong> Start, pause, stop. To the left of it the screens and the topic suffix</li>
<li data-n="3"><strong>Sources</strong> Microphone and computer audio with device and level</li>
<li data-n="4"><strong>Transcript</strong> Every paragraph with time, source and speaker</li>
<li data-n="5"><strong>Tools</strong> Translation, text size, copy, folder, speakers, Clear All</li>
<li data-n="6"><strong>Summary</strong> The running summary, above it its options</li>
<li data-n="7"><strong>Additional information</strong> Notes and screenshots for the transcript</li>
<li data-n="8"><strong>Models and status</strong> Models in use, load of the PC, version</li>
</ol>
<h2 id="views">Simple or Extended?</h2>
<p>Switch at the top right. Only what you see changes; whatever is running keeps running.</p>
<table><tr><th>View</th><th>Made for</th></tr>
<tr><td><b>Simple</b></td><td>Recording, reading along and translating. Nothing else is shown.</td></tr>
<tr><td><b>Extended</b></td><td>Adds summary, screens, topic, search, files and names for the speakers.</td></tr></table>
<h2 id="window-more">More</h2>
<details><summary>What do the dots on the models mean?</summary><div><p>Main colour (blue in scheme A): installed, not loaded yet. Orange: loaded and ready. Grey: not installed.</p></div></details>
<details><summary>Close, hide, exit</summary><div><p><b>X</b> hides the app in the notification area; a recording continues. A double-click on the icon brings it back.</p><p>The power button at the top right exits the app as soon as open files are saved. <b>Cancel &amp; exit</b> does not wait; unfinished results can be lost.</p></div></details>
<details><summary>Use it from the notification area and the taskbar</summary><div><p>A right-click on the icon starts, pauses and stops recordings, with screens and summary if you like. The app first asks for the topic: Enter continues, Esc cancels. A small dot on the icon shows a running recording.</p></div></details>
<details><summary>Resize transcript and summary</summary><div><ul><li>Drag the line between the two columns; a double-click resets it.</li><li><b>A−</b> and <b>A+</b> change the text size.</li><li>If you have scrolled up, <b>Jump to latest</b> takes you back to the end.</li></ul></div></details>
<details><summary>Load of the PC and long model names</summary><div><p>The Extended view shows CPU, GPU, SSD and RAM at the bottom right; a click opens the Task Manager. Point to a shortened model name to read it in full.</p></div></details>
</article>

<article class="page" id="recording" data-group="Meetings" data-nav="Record">
<h1>Record a meeting</h1>
<p class="lead">Start it, let it run, read it afterwards. You do not need to take notes.</p>
<ol class="steps">
<li><strong>Enter a topic</strong>For example “Quarterly planning”. It appears in all file names. The field is in the Extended view. If you leave it empty, the app offers it once more after you stop.</li>
<li><strong>Start recording</strong>The transcript grows paragraph by paragraph.</li>
<li><strong>Read along</strong>Open the <a href="#summary">summary</a> or the <a href="#translation">translation</a> when you need them, even in the middle of a recording.</li>
<li><strong>Stop</strong>The app finishes the last paragraphs and saves everything in one folder.</li>
</ol>
<div class="box warn"><p><b>Tell the others that you are recording.</b> The app does not inform anyone for you.</p></div>
<h2 id="recording-new">Start a new meeting</h2>
<p><b>Clear All</b> above the transcript starts from the beginning. A running recording is stopped and saved first. Saved recordings are kept.</p>
<h2 id="recording-call">Get a reminder for calls</h2>
<p>When a call begins in Teams, Zoom, Webex, Slack, Skype or GoTo Meeting, the app offers a recording at the bottom right, and offers to stop it when the call ends. Nothing starts by itself. Calls in a web browser are not detected.</p>
<h2 id="accuracy">Fast, Balanced or Accurate</h2>
<p>With the Parakeet models you choose this above the transcript (Extended view). <b>Accurate</b> checks every finished paragraph once more, so its text can change after a few seconds. The choice applies from the next recording.</p>
<h2 id="recording-more">More</h2>
<details><summary>What happens when the PC sleeps or is locked?</summary><div><p>Locking does no harm. During a recording the PC does not go to sleep by itself either. If you close the lid, the recording pauses and continues after the PC wakes up. The transcript notes the gap.</p></div></details>
<details><summary>Long recordings</summary><div><p>A new file part begins every 30 minutes. Sound and text continue without a break. You change the length in <b>Settings › Recording</b>.</p></div></details>
<details><summary>What happens when something fails?</summary><div><ul><li>If the recognition fails, the sound is still recorded and the app restarts the recognition. After three attempts it records only the sound.</li><li>If the app crashes, it restarts, saves what it has and continues recording in a new folder.</li><li>A notice appears when less than 1 GB of disk space is free.</li></ul><p>You can create missing text from the MP3 later: <a href="#transcribe">Transcribe files</a>.</p></div></details>
<details><summary>The loudspeakers are transcribed twice</summary><div><p>Leave <b>Remove loudspeaker echo from the microphone</b> switched on (Settings › Recording). It needs a few seconds to take effect. With headphones the problem does not occur.</p></div></details>
<details><summary>Quiet and loud voices</summary><div><p>The <b>level adjustment</b> raises quiet voices for the recognition and lowers loud ones. The saved MP3 stays unchanged.</p></div></details>
</article>

<article class="page" id="summary" data-group="Meetings" data-nav="Summarize">
<h1>Have the meeting summarized</h1>
<p class="lead">A local model notes what was discussed and decided while you are still talking.</p>
<div class="two"><div>
<ol class="steps">
<li><strong>Open the summary</strong>Click <b>Summary</b> in the Extended view. The column opens on the left.</li>
<li><strong>Switch on the automatic summary</strong>With <b>Auto</b> a new section is added every few minutes. Set the interval beside it (0.5 to 30 minutes).</li>
<li><strong>Or on demand</strong><b>Rebuild all</b> summarizes the whole transcript, also after <b>Stop</b>. It replaces the earlier sections.</li>
</ol></div>
[[fig summary-menu-light.png | The summary column with the choice of the model.]]</div>
<h2 id="summary-language">Choose the language</h2>
<p><b>Auto</b> uses the language that was spoken most. If it should always be the same one, choose it in the list.</p>
<h2 id="summary-own">Say what matters to you</h2>
<p>In <b>Settings › Meeting Summary</b> you write what the summary should focus on. For example:</p>
<ul><li>“Bullet points only, ten at most.”</li><li>“Only decisions and open questions, with the names of those responsible.”</li></ul>
<div class="box warn"><p><b>Check important statements.</b> Summaries are AI text and can get facts wrong.</p></div>
<h2 id="summary-more">More</h2>
<details><summary>Which model, and how fast is it?</summary><div><p>The fast Qwen3.5 2B is included; the more accurate Qwen3.5 9B is recommended. All levels are listed under <a href="#models-summary">Choose models</a>, measured values under <a href="#technical-measured">Technical details</a>.</p></div></details>
<details><summary>Stop a running summary</summary><div><p><b>Cancel</b> stops it. Finished sections stay.</p></div></details>
<details><summary>Overall summary after Stop</summary><div><p>In <b>Settings › Meeting Summary</b> you decide whether a summary of the whole recording is written automatically after each one.</p></div></details>
</article>

<article class="page" id="translation" data-group="Meetings" data-nav="Translate">
<h1>Translate into a second language</h1>
<p class="lead">Beside the transcript every finished paragraph appears in the language of your choice.</p>
<div class="two"><div>
<ol class="steps">
<li><strong>Click the translation symbol</strong>It is the character with the A above the transcript. A second column opens on the right.</li>
<li><strong>Choose the language</strong>The list is right beside it, with twelve languages. A change translates everything again.</li>
</ol>
<p>Another click on the symbol closes the column.</p></div>
[[fig main-simple-translation.png | The original on the left, the translation on the right.]]</div>
<h2 id="translation-better">Translate more accurately</h2>
<p>TranslateGemma 4B is included. The larger <b>TranslateGemma 12B</b> translates more accurately but more slowly (7.3 GB download, about 9 GB of memory). Click <b>Translation</b> at the bottom to download and use it.</p>
<h2 id="translation-more">More</h2>
<details><summary>The translation is late</summary><div><p>A paragraph is translated once it is finished, and the transcript always comes first. The bars below the text show what is waiting: sound on the left, paragraphs to translate on the right. <b>Stop</b> translates everything that is waiting before it saves.</p></div></details>
<details><summary>A paragraph is not translated</summary><div><p>It is probably already in the chosen language. Then it stays as it is.</p></div></details>
<details><summary>Where is the translation saved?</summary><div><p>In a text file of its own beside the transcript. The language is in the file name.</p></div></details>
</article>

<article class="page" id="speakers" data-group="Meetings" data-nav="Name the speakers">
<h1>Who said what?</h1>
<p class="lead">The app tells voices apart and remembers the names if you like.</p>
<ol class="steps">
<li><strong>Click the people symbol</strong>It is above the transcript in the Extended view. There is one field for each voice: Speaker 1, Speaker 2 and so on.</li>
<li><strong>Enter names</strong>A name replaces the number everywhere, also in everything said before.</li>
<li><strong>Confirm it next time</strong>When the app recognizes the voice again, the name is shown in grey. <b>✓</b> accepts it, <b>✕</b> rejects it.</li>
</ol>
<div class="box warn"><p><b>The labels are a help, not proof.</b> Short remarks, people talking at once, similar voices and more than about six people are often assigned wrongly.</p></div>
<h2 id="speakers-same">The same person sounds different</h2>
<p>A voice sounds different through a headset than in the room. If someone is not recognized, choose the person with <b>▾</b> beside the field. The app learns the new sound as well.</p>
<p>If someone has already been saved twice, open <b>Settings › Speakers</b> and click <b>Merge into …</b> beside the profile. This cannot be undone.</p>
<h2 id="speakers-profiles">Review and tidy up voice profiles</h2>
<p><b>Settings › Speakers</b> shows everyone who is saved. Under <b>Details</b> you can listen to the passages a voice was learned from. <b>✕</b> removes one that does not belong.</p>
<h2 id="speakers-more">More</h2>
<details><summary>How the recognition works</summary><div>[[wide diagram-speakers.png | From a paragraph to a learned voice. A name counts only when you confirm it.]]<p>After <b>Stop</b> the app compares all voices once more, knowing the whole meeting, and corrects the labels.</p></div></details>
<details><summary>Two people are in one paragraph</summary><div><p>With the Parakeet models the app splits a paragraph when the voice changes. Each voice needs about three seconds for that. Whisper and Nemotron keep one speaker per paragraph.</p></div></details>
<details><summary>Switch off speaker recognition</summary><div><p><b>Settings › Speakers › Recognize speakers</b>.</p></div></details>
<details><summary>What do the scales in a profile mean?</summary><div><p>They describe the voice: pitch, melody, timbre, pace, pauses and clarity. With three or more people a table compares how similar two voices are.</p></div></details>
</article>

<article class="page" id="screens" data-group="Meetings" data-nav="Pictures and notes">
<h1>Add slides, notes and screenshots</h1>
<p class="lead">For everything that is shown or written but not spoken. Both are in the Extended view.</p>
<h2 id="screens-record">Record the screen as well</h2>
<ol class="steps">
<li><strong>Point to a monitor symbol</strong>Its number appears on the matching screen, so you know which one it is.</li>
<li><strong>Click it</strong>The symbol turns coloured and the screen is recorded. A second click switches it off. This works before and during a recording.</li>
</ol>
<p>A picture is taken every 15 seconds, but only when something has changed. After <b>Stop</b> they become a video. The app also reads visible text and shows it in the transcript as <em>Screen text</em>.</p>
<div class="box warn"><p><b>Mind confidential content.</b> The pictures show everything on the screen. They stay on your computer, but they are not encrypted there.</p></div>
<h2 id="additional-info">Add a note or a screenshot</h2>
<p>Open <b>Additional information</b> below the transcript. Then:</p>
<ul><li>write a note and press <kbd>Enter</kbd>,</li><li>paste text or a screenshot with <kbd>Ctrl</kbd> + <kbd>V</kbd>,</li><li>or drag a picture file into it.</li></ul>
<p>The entry appears in the transcript at the moment you added it. It is clearly marked as not spoken and helps the summary with names and numbers. <b>✕</b> removes it; for ten seconds you can undo that.</p>
<h2 id="screens-more">More</h2>
<details><summary>Set the interval, quality and video</summary><div><p><b>Settings › Screens</b>: interval of the pictures (2 seconds to 2 minutes), picture quality, video and screen text. To save space, the single pictures can be deleted once the video is finished.</p>
[[fig screen-settings.png | The settings for screens.]]</div></details>
<details><summary>Where do pictures and screenshots go?</summary><div><p>Into the folder of the meeting. Screenshots you pasted are in its subfolder <code>Add. Info</code>.</p></div></details>
<details><summary>Notes before the start or after Stop</summary><div><p>What you add before appears at the beginning of the next recording. What you add after <b>Stop</b> goes to the end.</p></div></details>
</article>

<article class="page" id="dictation" data-group="Dictation" data-nav="Dictate">
<h1>Dictate in any program</h1>
<p class="lead">The text appears where your cursor is: in e-mails, chats, documents.</p>
<ol class="steps">
<li><strong>Press <kbd>Ctrl</kbd> + <kbd>Space</kbd></strong>A small window appears at the bottom of the screen. Wait for the short sound.</li>
<li><strong>Speak</strong>You see the text while you speak.</li>
<li><strong>Press <kbd>Ctrl</kbd> + <kbd>Space</kbd> again</strong>The text is pasted. Your clipboard stays as it was.</li>
</ol>
<div class="box"><p><b>Tip:</b> You can also hold the keys down while you speak.</p></div>
[[fig dictation-recording.png | The dictation window while you speak, with the three buttons on the right.]]
<table><tr><th>Button</th><th>What it does</th></tr>
<tr><td><b>✕</b> or <kbd>Esc</kbd></td><td>Cancels, nothing is pasted.</td></tr>
<tr><td><b>✎</b></td><td>Ends the dictation and opens the prompts.</td></tr>
<tr><td><b>⏎</b></td><td>Ends the dictation and pastes the text.</td></tr></table>
<h2 id="dictation-prompt">Turn it into an e-mail</h2>
<div class="two"><div>
<ol class="steps">
<li><strong>Press <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>Space</kbd></strong>Or click ✎ during a dictation.</li>
<li><strong>Speak and finish</strong>Talk freely, keywords are enough.</li>
<li><strong>Choose a prompt</strong>By click or number. <kbd>0</kbd> pastes the text unchanged.</li>
<li><strong>Wait for the countdown</strong>Click the right place meanwhile. <kbd>Enter</kbd> pastes at once.</li>
</ol></div>
[[fig dictation-menu.png | Six prompts that you can change.]]</div>
<h2 id="dictation-more">More</h2>
<details><summary>The whole process as a picture</summary><div>[[wide diagram-dictation.png | Speak, then paste the text unchanged or have it rewritten first.]]</div></details>
<details><summary>The beginning of my sentence is missing</summary><div><p>Speak only after the sound. Many microphones need up to a second, Bluetooth headsets about two. Afterwards the microphone stays open for five minutes, and the next dictation starts at once.</p></div></details>
<details><summary>The window reports silence</summary><div><p>No sound has arrived for six seconds. Check whether the microphone is muted, unplugged or another device is selected.</p></div></details>
<details><summary>The text was not pasted</summary><div><p>No text field was active. The result is then in the clipboard: click the right place and press <kbd>Ctrl</kbd> + <kbd>V</kbd>.</p>
[[fig dictation-countdown.png | During the countdown you can click the right place.]]</div></details>
<details><summary>Dictate during a recording</summary><div><p>That works. The microphone of the recording pauses meanwhile, and the transcript notes it.</p></div></details>
<details><summary>Find earlier dictations</summary><div><p><b>Settings › Dictation History</b> lists them all: listen, copy again or rewrite with another prompt.</p></div></details>
<p>You change keys, sounds, prompts and writing style under <a href="#dictation-options">Adapt dictation</a>.</p>
</article>

<article class="page" id="dictation-options" data-group="Dictation" data-nav="Adapt dictation">
<h1>Adapt dictation to you</h1>
<p class="lead">Set keys, prompts and writing style the way you work.</p>
<p class="jump"><span>On this page:</span> <a href="#options-keys">Keys</a> <a href="#options-prompts">Prompts</a> <a href="#options-style">Writing style</a> <a href="#options-text">Text and pasting</a> <a href="#options-more">More</a></p>
<h2 id="options-keys">Other keys</h2>
<p>In <b>Settings › Dictation</b>. The app checks at once whether the keys are free. There you also choose whether to press once or to hold the keys down.</p>
<h2 id="options-prompts">Your own prompts</h2>
<p>In <b>Settings › Prompts &amp; Style</b> you change the six entries of the menu. A prompt is simply an instruction, for example:</p>
<div class="box"><p><b>Task list:</b> Turn the text into a list of tasks. Write one task per line, begin with a verb and leave out everything else.</p></div>
<h2 id="options-style">Your writing style</h2>
<p>On the same page, describe how you write: how you address people, formal or casual, short or long sentences, emojis or none. Prompts that say “in my style” follow it.</p>
<h2 id="options-text">Text and pasting</h2>
<table><tr><th>I would like …</th><th>Setting on the page “Dictation”</th></tr>
<tr><td>No “uh” and “um” in the text</td><td>Remove hesitation sounds (already on)</td></tr>
<tr><td>Fewer spelling mistakes</td><td>Correct spelling and misheard words. Takes a little longer, rephrases nothing</td></tr>
<tr><td>Several dictations in a row</td><td>Space after the text</td></tr>
<tr><td>To send chat messages at once</td><td>Enter after pasting. Can be set for each prompt</td></tr>
<tr><td>Quiet while I speak</td><td>Mute the loudspeakers</td></tr>
<tr><td>More time before pasting</td><td>Countdown: off, 2, 3 or 5 seconds</td></tr></table>
<h2 id="options-more">More</h2>
<details><summary>Dictation should start faster</summary><div><p>Two settings help:</p><ul><li><b>Keep the microphone open after a dictation</b> (Settings › Dictation). Windows shows the microphone as in use meanwhile; sound outside a dictation is discarded at once.</li><li>How long the models stay ready (Settings › Prompts &amp; Style). The default is 10 minutes; never unloading them needs more memory all the time.</li></ul></div></details>
<details><summary>Spell names and technical terms correctly</summary><div><p>Enter them in <b>Settings › Glossary</b>, one term per line. This also applies to meetings and files.</p>
[[fig glossary.png | The glossary with your own terms.]]</div></details>
<details><summary>Delete old dictations automatically</summary><div><p>Every dictation is saved with its sound and text. In <b>Settings › Dictation</b> you decide whether they are deleted after 7, 30, 90 or 365 days or only the newest are kept. Default: keep all.</p></div></details>
</article>

<article class="page" id="transcribe" data-group="Files" data-nav="Transcribe files">
<h1>Turn existing recordings into text</h1>
<p class="lead">For voice memos, conference recordings and videos.</p>
<ol class="steps">
<li><strong>Drag files into the window</strong>Or click <b>Transcribe files</b> at the top of the Extended view. Several at once work too.</li>
<li><strong>Choose what you need</strong>The model, whether to recognize speakers, and a summary with it.</li>
<li><strong>Start</strong>You see the progress of each file. <b>Cancel</b> stops it.</li>
</ol>
<h2 id="transcribe-where">Where is the result?</h2>
<p>Every file gets a folder of its own with transcript and summary. Under <b>Save transcripts in</b> you choose the place: the transcript folder, the folder of the original file or another one. The app remembers your choice.</p>
<h2 id="transcribe-more">More</h2>
<details><summary>Which formats work?</summary><div><p>MP3, WAV, M4A, FLAC, OGG, MP4, MKV, MOV, WEBM and other common formats.</p></div></details>
<details><summary>Can I record at the same time?</summary><div><p>No. While this window is open no recording starts, and the other way round.</p></div></details>
<details><summary>Does the chosen model also apply to meetings?</summary><div><p>No, only to this job.</p></div></details>
</article>

<article class="page" id="files" data-group="Files" data-nav="Search and storage">
<h1>Find meetings and files again</h1>
<p class="lead">Search all meetings or open the right folder directly.</p>
<h2 id="files-search">Search all meetings</h2>
<p><kbd>Ctrl</kbd> + <kbd>F</kbd> or the magnifier at the top of the window. It finds meetings that contain all your words, in transcripts, translations, summaries, screen text and topics. Put a fixed phrase in quotation marks.</p>
[[fig search.png | The meetings found on the left, the passages on the right.]]
<h2 id="files-folders">One folder per meeting</h2>
<p>The folder symbol with the stack opens all recordings, the open folder above the transcript the current one. The name consists of date, time, topic and duration, for example <code>…_Atlas (75 min)</code>. Inside:</p>
<table><tr><th>File</th><th>Contents</th></tr>
<tr><td><code>.mp3</code></td><td>The sound: your microphone on the left, computer audio on the right</td></tr>
<tr><td><code>.txt</code></td><td>The transcript. The model is at the end of the name</td></tr>
<tr><td><code>.translation-….txt</code></td><td>The translation, with the language in the name</td></tr>
<tr><td><code>.summary.txt</code></td><td>The summary</td></tr>
<tr><td><code>.mp4</code>, <code>.screen-ocr.txt</code></td><td>Screen video and the text read from the screen</td></tr>
<tr><td><code>Add. Info</code></td><td>Screenshots you pasted</td></tr></table>
<h2 id="files-where">What is stored where</h2>
<p>Everything is in the folder <code>Portable</code>, beside the app:</p>
<table><tr><th>Place</th><th>Contents</th></tr>
<tr><td><code>Transcripts</code></td><td>Meetings, dictations in the subfolder <code>Dictations</code></td></tr>
<tr><td><code>tka-Scribe.json</code></td><td>Your settings</td></tr>
<tr><td><code>glossary.txt</code></td><td>Your glossary</td></tr>
<tr><td><code>voice-profiles.json</code>, <code>voice-samples</code></td><td>Voice profiles and short voice samples. Treat them as confidentially as your recordings</td></tr>
<tr><td><code>models</code></td><td>The models</td></tr>
<tr><td><code>Manual</code></td><td>This manual</td></tr></table>
<p>The installed version keeps your data in <code>%LOCALAPPDATA%\tka-Scribe</code>.</p>
<h2 id="files-more">More</h2>
<details><summary>Save recordings in another place</summary><div><p><b>Settings › General</b>, section “Shared folder”. If the folder is beside the app, it moves along with it.</p></div></details>
<details><summary>What does <code>_part1-3</code> in the name mean?</summary><div><p>Part 1 of 3. Long recordings are split every 30 minutes. While recording, the parts are just called <code>_part1</code>, <code>_part2</code>.</p></div></details>
<details><summary>Large files during the recording</summary><div><p>Until it is saved, working files are in the folder, about 230 MB per hour. After a crash the app turns them into an MP3 on its next start.</p></div></details>
<details><summary>The settings file is damaged</summary><div><p>The app does not overwrite it but keeps it as <code>.corrupt-…json</code> and begins with the default values.</p></div></details>
</article>

<article class="page" id="models" data-group="Set Up" data-nav="Choose models">
<h1>Choose the right model</h1>
<p class="lead">The included models are enough to begin with. Change them only when something is missing.</p>
<p class="jump"><span>On this page:</span> <a href="#models-text">Transcription</a> <a href="#models-summary">Summary</a> <a href="#models-translation">Translation</a> <a href="#models-change">Change, download, delete</a></p>
<h2 id="models-text">Transcription</h2>
<table><tr><th>I would like …</th><th>Model</th><th>Download</th></tr>
<tr><td>English and German without setting anything</td><td><b>Parakeet Ultra</b> (default, 25 languages)</td><td>included</td></tr>
<tr><td>Very small and fast</td><td><b>TinyASR</b> (74 languages)</td><td>30–40 MB per language pack</td></tr>
<tr><td>High accuracy, 14 languages</td><td><b>Cohere Transcribe 2</b></td><td>2.4 GB</td></tr>
<tr><td>A language that is missing elsewhere</td><td><b>Whisper Large v3</b> (99 languages)</td><td>1.1 GB</td></tr>
<tr><td>Everything directly in English</td><td><b>Whisper Medium</b></td><td>optional</td></tr></table>
<details><summary>More transcription models</summary><div><ul><li><b>Cohere Transcribe 2 Nano</b>: the same 14 languages, smaller (0.5 GB), slightly less accurate according to its maker.</li><li><b>Qwen3-ASR 1.7B</b>: 30 languages, accuracy before speed.</li><li><b>Nemotron 3.5</b>: very low delay, uses your glossary while listening.</li><li><b>Whisper Base</b>: like Medium, smaller and faster.</li><li><b>Parakeet TDT v3</b>: the standard alternative from NVIDIA.</li></ul></div></details>
<details><summary>TinyASR: choose languages</summary><div><p>Click <b>Languages …</b> on the card and choose only what is spoken in your meetings. This saves space, and the language is recognized more reliably. Larger models are more accurate.</p></div></details>
<h2 id="models-summary">Summary and dictation prompts</h2>
<table><tr><th>Level</th><th>Model</th><th>Size</th></tr>
<tr><td>Fast</td><td><b>Qwen3.5 2B</b></td><td>1.3 GB, included</td></tr>
<tr><td>Medium, good for dictation</td><td><b>Qwen3.5 4B</b></td><td>2.7 GB</td></tr>
<tr><td>Balanced, recommended</td><td><b>Qwen3.5 9B</b></td><td>5.7 GB</td></tr>
<tr><td>High quality, about 16 GB of RAM</td><td><b>Qwen3.6 35B-A3B</b></td><td>17.7 GB</td></tr>
<tr><td>Large, best with a graphics card</td><td><b>Ternary Bonsai 2.5 27B</b></td><td>7.7 GB</td></tr></table>
<h2 id="models-translation">Translation</h2>
<p><b>TranslateGemma 4B</b> is included. <b>TranslateGemma 12B</b> (7.3 GB) is more accurate and slower.</p>
<h2 id="models-change">Change, download, delete</h2>
<div class="two"><div>
<ol class="steps">
<li><strong>Click the model at the bottom of the window</strong>The one in use is at the top, below it the recommended and the other installed ones.</li>
<li><strong>Click another model</strong>If it is not installed yet, the download starts. You can pause it and continue later.</li>
</ol>
<p>During a recording the transcription model is locked. Press <b>Stop</b> first.</p>
<p>The bin on the card deletes a model after asking you. The default model and the transcription model in use are protected.</p></div>
[[fig model-menu-light.png | On every card: quality, speed and size.]]</div>
<details><summary>Manage all models on one page</summary><div><p><b>Settings › Models</b> has one tab per task, with download and delete.</p>
[[fig models-settings.png | Settings › Models.]]</div></details>
</article>

<article class="page" id="settings" data-group="Set Up" data-nav="Settings">
<h1>What you set where</h1>
<p class="lead">The gear at the top right or <kbd>Ctrl</kbd> + <kbd>,</kbd> opens the settings. Changes take effect with <b>Apply</b>.</p>
<p class="jump"><span>On this page:</span> <a href="#settings-look">Appearance and start</a> <a href="#settings-recording">Recording</a> <a href="#settings-dictation">Dictation</a> <a href="#settings-models">Performance</a> <a href="#settings-more">More</a></p>
<h2 id="settings-look">Appearance and start</h2>
<table><tr><th>I would like …</th><th>Page “General”</th></tr>
<tr><td>Other colours</td><td>Color scheme: A Orange/Blue, B Black/Grey, C Teal/Amber</td></tr>
<tr><td>Light or dark</td><td>Appearance, or the same as Windows</td></tr>
<tr><td>English or German</td><td>Program language</td></tr>
<tr><td>More room for the transcript</td><td>Spacing: Compact</td></tr>
<tr><td>To start it when I sign in</td><td>Start with Windows. The app then waits in the notification area</td></tr>
<tr><td>Another place for my files</td><td>Shared folder</td></tr></table>
<h2 id="settings-recording">Recording</h2>
<table><tr><th>I would like to set …</th><th>Page</th></tr>
<tr><td>Files, length of a part, level, echo, call reminder, keeping the PC awake</td><td>Recording</td></tr>
<tr><td>My own instructions for summaries</td><td>Meeting Summary</td></tr>
<tr><td>Voices</td><td>Speakers</td></tr>
<tr><td>Interval and quality of screen pictures</td><td>Screens</td></tr>
<tr><td>Names and technical terms</td><td>Glossary</td></tr></table>
[[fig recording-settings.png | The page “Recording”.]]
<h2 id="settings-dictation">Dictation</h2>
<table><tr><th>I would like to set …</th><th>Page</th></tr>
<tr><td>Keys, sounds, countdown, pasting</td><td>Dictation</td></tr>
<tr><td>Prompts and writing style</td><td>Prompts &amp; Style</td></tr>
<tr><td>Earlier dictations</td><td>Dictation History</td></tr></table>
<h2 id="settings-models">Performance</h2>
<p>On the page <b>Models</b>, with one tab per task:</p>
<table><tr><th>Setting</th><th>Meaning</th></tr>
<tr><td>Processor</td><td>Auto, CPU or GPU. Auto is almost always right: it measures once per model which one is faster on this PC</td></tr>
<tr><td>Processing intensity</td><td>How much of the PC summary and translation may use</td></tr>
<tr><td>Context size</td><td>How much text the model sees at once. More needs more memory</td></tr>
<tr><td>Thinking</td><td>The model reasons longer before it writes (default: off)</td></tr>
<tr><td>Memory reservation</td><td>Fewer calculation steps reserve less memory; the text stays the same</td></tr></table>
[[fig summary-settings.png | The settings of the summary model in dark mode.]]
<h2 id="settings-more">More</h2>
<details><summary>Reset something to its default</summary><div><p>In every list the default is marked with <em>(default)</em>. <b>Reset to defaults</b> applies only to the chosen model.</p></div></details>
<details><summary>What is under “Info”?</summary><div><p>Version, folders, all keyboard shortcuts and the licenses.</p></div></details>
<details><summary>Larger text in all windows</summary><div><p>The app follows the text size set in Windows.</p></div></details>
</article>

<article class="page" id="update" data-group="Set Up" data-nav="Update">
<h1>Update and move</h1>
<p class="lead">Settings, glossary, recordings and models are kept.</p>
<ol class="steps">
<li><strong>Check for updates</strong>The button is at the bottom right beside the version.</li>
<li><strong>Click the new version</strong>If there is one, it is shown there in colour. You then see what is new.</li>
<li><strong>Download and install</strong>The app checks the download, closes, replaces the program and starts again.</li>
</ol>
[[fig update-window.png | The window with the news.]]
<div class="box"><p><b>Not during a recording.</b> End it with <b>Stop</b> first.</p></div>
<h2 id="update-auto">Check automatically</h2>
<p>In <b>Settings › General</b> you switch on a check once a day. Nothing is installed unless you confirm it.</p>
[[fig update-available.png | A new version appears beside the version number.]]
<h2 id="update-move">Move the folder</h2>
<p>Exit the app and move the whole folder. Only <b>Start with Windows</b> has to be switched on again afterwards.</p>
<h2 id="update-more">More</h2>
<details><summary>What is sent?</summary><div><p>Only the question to GitHub whether there is a new version. No user data. The download is compared with its published checksum (SHA-256).</p></div></details>
<details><summary>Update with the complete ZIP</summary><div><p>Exit the app and replace only <code>Program</code>, <code>Manual</code> and <code>tka-Scribe.exe</code> in the folder <code>Portable</code> with the new ones. Do not extract the ZIP over the old folder: it contains default settings and an empty glossary.</p></div></details>
<details><summary>What has changed?</summary><div><p>A click on the version number at the bottom right opens the changelog.</p>
[[fig changelog.png | The changelog.]]</div></details>
</article>

<article class="page" id="faq" data-group="Help" data-nav="Solve problems">
<h1>Solve problems</h1>
<p class="lead">Click what you see right now.</p>
<p class="jump"><span>On this page:</span> <a href="#faq-recording">Recording and transcript</a> <a href="#faq-text">Summary and dictation</a> <a href="#faq-app">App and PC</a></p>
<h2 id="faq-recording">Recording and transcript</h2>
<details id="faq-no-text"><summary>No text appears</summary><div><ol><li>Is the source ticked?</li><li>Does the level beside it move? If not, choose another device.</li><li>Is it the first start? Then loading can take a few minutes.</li><li>Does the window show <em>● No transcript</em>? Click <b>Restart recognition</b> in the notice.</li></ol></div></details>
<details id="faq-audio"><summary>Computer audio is missing</summary><div><p>Under <b>Computer audio</b> there must be the device you hear the meeting with. When in doubt choose <b>Windows default device</b>.</p></div></details>
<details id="faq-english"><summary>Everything is in English</summary><div><ul><li><b>The transcript:</b> Whisper Medium and Base always translate into English. Choose Parakeet Ultra.</li><li><b>The program:</b> Settings › General › Program language.</li></ul></div></details>
<details id="faq-bluetooth"><summary>A Bluetooth device has failed</summary><div><p>The app reconnects by itself where possible. The sound of the time in between is missing.</p></div></details>
<h2 id="faq-text">Summary and dictation</h2>
<details id="faq-no-model"><summary>“No model selected”</summary><div><p>No model for summaries is installed. Click <b>Summary</b> at the bottom and choose one. The transcript is not affected.</p></div></details>
<details id="faq-language"><summary>The summary is in the wrong language</summary><div><p>In the options choose a fixed language instead of <b>Auto</b> and click <b>Rebuild all</b>.</p></div></details>
<details id="faq-prompt"><summary>A dictation prompt takes long</summary><div><p>Choose a smaller summary model. <a href="#models-summary">Compare models</a></p></div></details>
<details id="faq-muted"><summary>The loudspeakers stay muted after a dictation</summary><div><p>This happens only when the program is ended during a dictation. Switch the sound on again in Windows.</p></div></details>
<h2 id="faq-app">App and PC</h2>
<details id="faq-gone"><summary>The app has disappeared</summary><div><p>It keeps running in the notification area, at the bottom right beside the clock. Double-click the icon or start the app once more.</p></div></details>
<details id="faq-slow"><summary>It is slow, or memory is low</summary><div><p>Close other programs. If that does not help, choose a smaller model or a longer interval between summaries. The warning about low memory is an estimate; the model is loaded anyway.</p></div></details>
<details id="faq-blocked"><summary>“Windows did not allow tka-Scribe to start”</summary><div><p>Windows, the antivirus program or a company rule has blocked the program.</p><ol><li>Extract the ZIP into a local folder, for example <code>C:\Tools\tka-Scribe</code>.</li><li>Look under <b>Windows Security › Protection history</b>.</li><li>On a company device ask your IT department. Details are in <code>%LOCALAPPDATA%\tka-Scribe\launcher-errors.txt</code>.</li></ol></div></details>
<h2 id="faq-else">None of this helps?</h2>
<p>Ask <a href="#helper">Scribe Helper</a>, the small figure at the top of the window. For an error report, <b>Settings › General › Copy diagnostics</b> puts the necessary details into the clipboard, without transcripts or names.</p>
</article>

<article class="page" id="shortcuts" data-group="Help" data-nav="Keyboard shortcuts">
<h1>Keyboard shortcuts</h1>
<p class="lead">The two dictation shortcuts work in every program, the others only in tka-Scribe.</p>
<h2 id="shortcuts-everywhere">In every program</h2>
<table><tr><th>Keys</th><th>Effect</th></tr>
<tr><td><kbd>Ctrl</kbd> + <kbd>Space</kbd></td><td>Dictate and paste</td></tr>
<tr><td><kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>Space</kbd></td><td>Dictate and rewrite with a prompt</td></tr>
<tr><td><kbd>Esc</kbd></td><td>Cancel the dictation</td></tr></table>
<p>You can change both dictation shortcuts in <b>Settings › Dictation</b>.</p>
<h2 id="shortcuts-app">In tka-Scribe</h2>
<table><tr><th>Keys</th><th>Effect</th></tr>
<tr><td><kbd>F1</kbd></td><td>Open this manual</td></tr>
<tr><td><kbd>Ctrl</kbd> + <kbd>,</kbd></td><td>Open the settings</td></tr>
<tr><td><kbd>Ctrl</kbd> + <kbd>F</kbd></td><td>Search all meetings. In this manual: go to the search field</td></tr>
<tr><td><kbd>Ctrl</kbd> + <kbd>V</kbd></td><td>Paste text or a screenshot under “Additional information”</td></tr>
<tr><td><kbd>Ctrl</kbd> + <kbd>Z</kbd></td><td>Undo the last removal while it is offered</td></tr>
<tr><td><kbd>Esc</kbd></td><td>Close a window</td></tr></table>
</article>

<article class="page" id="helper" data-group="Help" data-nav="Scribe Helper">
<h1>Ask the app itself</h1>
<p class="lead">The small figure at the top of the window answers questions about the app, in the language you ask in.</p>
<div class="two"><div>
<ol class="steps">
<li><strong>Click the figure</strong>The chat opens right below it.</li>
<li><strong>Type a question</strong>For example “How do I start the translation?”. <kbd>Enter</kbd> sends it. Follow-ups such as “and in German?” work too.</li>
<li><strong>Go to the setting</strong>If the answer is about a setting, a button below it takes you straight there.</li>
</ol>
<p><b>✕</b> or <kbd>Esc</kbd> closes the chat. The next time a new conversation begins.</p></div>
[[fig helper-chat.png | A question and the answer with its help note.]]</div>
<h2 id="helper-check">Check the answer</h2>
<p><b>Show the help note</b> shows the checked text the answer is based on. When in doubt, the note is right.</p>
<h2 id="helper-more">More</h2>
<details><summary>How does the helper know?</summary><div><p>The app picks the fitting help notes, and the local summary model writes an answer from them. It also knows your current settings, for example your shortcuts. Nothing leaves your computer.</p></div></details>
<details><summary>How reliable is it?</summary><div><p>Small models (2B and 4B) make more mistakes; the chat says so. With Qwen3.5 9B or larger the answers are better. Without a model it shows the fitting note word for word.</p></div></details>
<details><summary>And if the question has nothing to do with the app?</summary><div><p>Then you get an answer that is not meant seriously. Please do not rely on it.</p></div></details>
<details><summary>Why does the figure move?</summary><div><p>So that you find it. Now and then it shows a small trick. If animations are switched off in Windows, it keeps still.</p></div></details>
</article>

<article class="page" id="limits" data-group="Help" data-nav="Privacy and limits">
<h1>What stays on your computer</h1>
<p class="lead">Sound, text and pictures do not leave your computer.</p>
<h2 id="limits-internet">When the internet is needed</h2>
<ul><li>To download models and updates.</li><li>To check for updates: one request to GitHub, without user data.</li></ul>
<p>Everything else works offline.</p>
<h2 id="limits-stored">What is stored</h2>
<ul><li>Meetings, dictations and voice samples are in your folder without encryption. Treat them like other personal files.</li><li>You can delete them in the Explorer, dictations also in the dictation history and voices in <b>Settings › Speakers</b>.</li><li>Technical diagnostics contain no transcripts and no sound.</li></ul>
<h2 id="limits-check">Where the AI gets it wrong</h2>
<p>Transcripts, summaries, translations and rewritten dictations can get words, languages and facts wrong. Check important things against the recording.</p>
<ul><li>Speakers: the voice model was trained with English speech. How well it labels German meetings has not been measured.</li><li>The time shown during a dictation and the memory shown for a model are estimates.</li></ul>
<h2 id="limits-tested">What has not been tested</h2>
<ul><li>The app is tested on Windows 11 (x64). Other Windows versions and many graphics cards are not tested.</li><li>There was no longer practical test with a real meeting for this version.</li><li>Saved files have English names and headers, also in the German program. A few rare messages can appear in English there.</li></ul>
</article>

<article class="page" id="technical" data-group="Help" data-nav="Technical details and terms">
<h1>Technical details and terms</h1>
<p class="lead">To look things up. You need none of this for everyday use.</p>
<p class="jump"><span>On this page:</span> <a href="#terms">Terms</a> <a href="#technical-measured">Measured values</a> <a href="#technical-whisper">Whisper</a> <a href="#technical-processor">Processor and graphics card</a> <a href="#name">The name</a></p>
<h2 id="terms">Terms</h2>
<table><tr><th>Term</th><th>Meaning</th></tr>
<tr><td>Transcription</td><td>Turning speech into text</td></tr>
<tr><td>Transcription model</td><td>The model that writes the transcript, for example Parakeet Ultra</td></tr>
<tr><td>Summary model</td><td>The language model for summaries, dictation prompts and Scribe Helper</td></tr>
<tr><td>Translation model</td><td>TranslateGemma, for the second column</td></tr>
<tr><td>Computer audio</td><td>Everything the computer plays, for example the others in a conference</td></tr>
<tr><td>Prompt</td><td>An instruction how your dictation is rewritten</td></tr>
<tr><td>Topic suffix</td><td>A topic that is added to all file names of a recording</td></tr>
<tr><td>Glossary</td><td>Your list of names and technical terms</td></tr>
<tr><td>Notification area</td><td>The small icons at the bottom right beside the clock</td></tr></table>
<h2 id="technical-measured">Measured values</h2>
<p>On the development PC with 16 cores. The values on your device are different.</p>
<table><tr><th>What</th><th>Time</th></tr>
<tr><td>First summary, German test conversation, 4 threads</td><td>Qwen3.5 2B: 23 s · 9B: 84 s · 35B: 85 s</td></tr>
<tr><td>Memory used for it at most</td><td>1.7 GB · 5.8 GB · 15.5 GB</td></tr>
<tr><td>Translation with TranslateGemma 4B</td><td>2 to 3 s per sentence, about 6.5 s for 300 characters</td></tr>
<tr><td>Scribe Helper with Qwen3.5 2B</td><td>First words after about 1 s (graphics card)</td></tr></table>
<h2 id="technical-whisper">How Whisper works</h2>
<ul><li>Whisper Medium and Base listen in passages of up to 6 and 4 seconds and translate directly into English. Whisper Large v3 keeps the original language, with up to 10 seconds per passage.</li><li>A speech detector first checks whether anyone is speaking. If an output repeats itself noticeably, it is checked once more.</li><li>Longer passages give more context but also more delay.</li></ul>
<div class="two pair">[[fig whisper-main.png | A translation by Whisper is marked as such.]]
[[fig whisper-settings.png | Length of a passage, pauses and CPU threads.]]</div>
<h2 id="technical-processor">Processor or graphics card</h2>
<p>With <b>Auto</b> the app measures every model once on this PC, for transcription, summary and translation, and remembers the faster way. It uses artificial speech and made-up text, at the first use or while it has nothing to do, never during a recording. If the memory of the graphics card is too small for a summary or translation model, a part of the model stays on the processor. If the graphics card fails, the app changes to the processor. The results are in <code>Program/diagnostics</code>.</p>
<h2 id="name">Why “Scribe”?</h2>
<p>In former times a scribe wrote for others: copied texts, kept registers, wrote letters and recorded what was said in councils and courts. tka-Scribe does the same on your computer, and like a good scribe it is discreet.</p>
</article>
'''
