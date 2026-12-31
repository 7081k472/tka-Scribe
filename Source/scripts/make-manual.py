"""Generate the self-contained English manual (offline HTML + native manual.json) from the frozen release identity and real WPF captures.

The same tree is shown in the app (logo button) and in 'Portable/Manual/index.html' (since 0.15.1.1 inside Portable; tka Build & Release Spec). Only tags the native viewer knows are used:
h1-h3, p, ul/ol/li, two-column tables, img/figure/figcaption, a, strong/em/code; div and section are containers. Keep tables at exactly two columns.
The native viewer also reads two classes: an image with class "wide" (the flow diagrams) uses the full width, and a div or p with class
"note", "tip" or "example" becomes a tinted call-out. Since 0.15.0.1 there is a German manual as well (manual-de.json, index-de.html, written by manual-de.py with the screenshots *-de.png); the program language decides which one the app shows."""
import argparse,html,json,re,shutil,struct
from html.parser import HTMLParser
from pathlib import Path

class ManualTree(HTMLParser):
    def __init__(self):
        super().__init__(convert_charrefs=True);self.root={'tag':'root','children':[]};self.stack=[self.root]
    def handle_starttag(self,tag,attrs):
        node={'tag':tag,'attrs':dict(attrs),'children':[]};self.stack[-1]['children'].append(node)
        if tag not in {'img','meta','link','br','hr','input'}:self.stack.append(node)
    def handle_endtag(self,tag):
        for i in range(len(self.stack)-1,0,-1):
            if self.stack[i]['tag']==tag:del self.stack[i:];return
    def handle_data(self,data):self.stack[-1]['children'].append({'tag':'#text','text':data})
    def body(self):
        def find(n):
            if n['tag']=='body':return n
            for c in n.get('children',[]):
                found=find(c)
                if found:return found
        return find(self.root)

# Colours are the tka tokens, scheme A · Orange/Blue (classic-light / classic-dark), the default of the app; the page follows the Windows
# light/dark setting. Header and hero show its logo, src/assets/tka-Scribe-classic.svg (user request 2026-12-13; until
# 0.15.0.3 Petrol/Amber). The app's manual window skips the svg and shows its own logo.
LOGO='<svg class="logo" viewBox="0 0 256 256" width="26" height="26" role="img" aria-label="tka-Scribe"><rect x="0" y="68" width="40" height="120" rx="6" fill="#026FA9"/><rect x="54" y="12" width="40" height="232" rx="6" fill="#026FA9"/><rect x="108" y="48" width="40" height="160" rx="6" fill="#026FA9"/><rect x="162" y="0" width="40" height="256" rx="6" fill="#026FA9"/><rect x="216" y="80" width="40" height="96" rx="6" fill="#026FA9"/><rect x="216" y="26" width="40" height="40" rx="6" fill="#D9530F"/></svg>'
CSS='''
:root{color-scheme:light dark;--base:#F5F5F5;--card:#FFFFFF;--elevated:#EBEBEB;--ink:#141414;--muted:#595959;--subtle:#595959;--border:#D4D4D4;--line:#E0E0E0;--accent:#026FA9;--accent-muted:#E0F2FE;--accent-text:#025E90;--amber:#D9530F;--amber-muted:#FFEDD5;--amber-text:#9A3412;--shadow:0 1px 2px #0000000f,0 4px 16px #0000000d}
@media(prefers-color-scheme:dark){:root{--base:#121212;--card:#1A1A1A;--elevated:#242424;--ink:#F0F0F0;--muted:#A0A0A0;--subtle:#A0A0A0;--border:#333333;--line:#2E2E2E;--accent:#026FA9;--accent-muted:#0D2538;--accent-text:#55B5E7;--amber:#D9530F;--amber-muted:#2E160B;--amber-text:#F0AC82;--shadow:none}}
*{box-sizing:border-box}html{scroll-behavior:smooth;scroll-padding-top:64px}body{margin:0;background:var(--base);color:var(--ink);font:16px/1.65 "Segoe UI Variable Text","Segoe UI",sans-serif}
header{position:sticky;top:0;z-index:2;background:var(--card);border-bottom:1px solid var(--border);padding:10px max(24px,calc((100vw - 1080px)/2));font-weight:600;display:flex;gap:12px;align-items:center}header .logo{display:block;flex:none}.hero .logo{display:block;margin-bottom:10px}header span{color:var(--muted);font-weight:400}
main{max-width:1080px;margin:auto;padding:0 24px 64px;counter-reset:chapter}
.hero{margin:0 -24px 24px;padding:48px 24px 36px;background:linear-gradient(135deg,var(--accent-muted),var(--base) 70%);border-bottom:1px solid var(--line)}.hero h1{font-size:clamp(44px,8vw,76px);line-height:1;letter-spacing:-.045em;margin:10px 0 14px}.hero .lead{font-size:clamp(19px,2.4vw,23px);max-width:760px;margin:0 0 10px}.hero p{max-width:760px}
.eyebrow{color:var(--accent-text);font-size:12px;font-weight:600}.build{font-size:13px;color:var(--muted);overflow-wrap:anywhere}
.cards{display:grid;grid-template-columns:repeat(3,1fr);gap:16px;margin:24px 0 8px}.card{background:var(--card);border:1px solid var(--border);border-top:3px solid var(--accent);border-radius:8px;padding:16px 18px;box-shadow:var(--shadow)}.card h3{margin:0 0 4px;font-size:17px}.card p{margin:0;color:var(--muted);font-size:15px}
a{color:var(--accent-text)}.button{display:inline-block;margin:6px 8px 0 0;padding:8px 16px;border-radius:6px;background:var(--accent);color:#fff;text-decoration:none;font-weight:600;font-size:15px}.button.ghost{background:transparent;color:var(--accent-text);border:1px solid var(--accent)}
@media(prefers-color-scheme:dark){.button.ghost{color:var(--accent-text)}}
nav{display:flex;gap:6px;flex-wrap:wrap;margin:8px 0 20px;padding:14px 16px;background:var(--card);border:1px solid var(--border);border-radius:8px}nav a{padding:4px 10px;border-radius:999px;background:var(--elevated);text-decoration:none;font-size:14px;color:var(--ink)}nav a:hover{background:var(--accent-muted);color:var(--accent-text)}
section{background:var(--card);border:1px solid var(--border);border-radius:8px;padding:28px 28px 20px;margin:18px 0;box-shadow:var(--shadow)}
section>h2{counter-increment:chapter;font-size:25px;line-height:1.25;margin:0 0 6px;display:flex;gap:12px;align-items:baseline}section>h2::before{content:counter(chapter,decimal-leading-zero);font-size:13px;font-weight:600;color:var(--accent-text);background:var(--accent-muted);border-radius:4px;padding:2px 6px;position:relative;top:-3px}
h3{font-size:17px;margin:22px 0 4px}.intro{color:var(--muted);font-size:17px;margin:0 0 16px}li{margin:6px 0}li::marker{color:var(--accent)}
code{font-size:14px;background:var(--elevated);padding:1px 5px;border-radius:4px;overflow-wrap:anywhere}kbd{font-size:13px;border:1px solid var(--border);border-bottom-width:2px;border-radius:4px;padding:0 5px;background:var(--elevated)}
ol.steps{list-style:none;counter-reset:step;padding:0}ol.steps>li{counter-increment:step;position:relative;padding-left:44px;margin:12px 0}ol.steps>li::before{content:counter(step);position:absolute;left:0;top:0;width:30px;height:30px;border-radius:50%;background:var(--accent);color:var(--card);font-weight:700;display:grid;place-items:center;font-size:14px}
.split{display:grid;grid-template-columns:1fr 360px;gap:28px;align-items:start}.pair{display:grid;grid-template-columns:1fr 1fr;gap:20px}.trio{display:grid;grid-template-columns:repeat(3,1fr);gap:16px}
figure{margin:12px 0}figure img{max-width:min(100%,440px);height:auto;display:block;border:1px solid var(--border);border-radius:8px;box-shadow:var(--shadow);background:#fff}figure.wide{margin:16px 0 20px}figure.wide img{max-width:100%}.pair img,.trio img{max-width:100%}figcaption{font-size:13px;color:var(--subtle);margin-top:8px}
table{border-collapse:collapse;width:100%;font-size:15px;margin:8px 0 12px}th,td{text-align:left;vertical-align:top;padding:10px 12px;border-bottom:1px solid var(--line)}th{background:var(--elevated);font-weight:600}tr:hover td{background:color-mix(in srgb,var(--accent-muted) 45%,transparent)}td:first-child{width:26%;font-weight:600}
.note,.tip,.example{border-left:4px solid var(--amber);padding:10px 16px;background:var(--amber-muted);border-radius:0 8px 8px 0;margin:14px 0}.tip{border-color:var(--accent);background:var(--accent-muted)}.example h3{margin-top:4px}.note strong:first-child,.tip strong:first-child{color:var(--amber-text)}.tip strong:first-child{color:var(--accent-text)}
footer{margin-top:32px;font-size:13px;color:var(--subtle)}
@media(max-width:820px){main{padding:0 16px 48px}.hero{margin:0 -16px 20px;padding:32px 16px 24px}.split,.pair,.trio,.cards{grid-template-columns:1fr}section{padding:18px 16px 12px}table{display:block;overflow-x:auto}header{padding:10px 16px}header span{display:none}}
@media print{header,nav,.button{display:none}section{break-inside:avoid;box-shadow:none}a{color:inherit}.hero{background:none}}
'''

# 0.12.5: the folder was called 'Description und Manual' until 0.12.4. Its images are taken over and the old folder, which holds only
# generated files (index.html, manual.json, images), is removed so that only one manual folder remains beside Portable.
def migrate(root,out):
    # 0.15.1.1 (user request 2026-12-13, tka Build & Release Spec): the manual moved from <workspace>/Manual into Portable/Manual.
    former=root/'Manual'
    if former.is_dir() and not out.exists():out.parent.mkdir(parents=True,exist_ok=True);former.rename(out)
    old=root/'Description und Manual'
    if not old.is_dir():return
    generated=all(p.is_dir() or p.name in ('index.html','manual.json','index-de.html','manual-de.json') or (p.parent.name=='images' and p.suffix.lower() in ('.png','.svg','.jpg')) for p in old.rglob('*'))
    if not generated:print('Old manual folder kept (it holds other files): '+str(old));return
    if not out.exists():old.rename(out);return
    (out/'images').mkdir(parents=True,exist_ok=True)
    for image in (old/'images').glob('*') if (old/'images').is_dir() else []:
        if not (out/'images'/image.name).exists():shutil.copy2(image,out/'images'/image.name)
    shutil.rmtree(old)

SMALL={'a','an','the','at','by','for','from','in','into','of','on','over','per','to','up','via','with','and','but','or','nor','so','yet','as','than'}
def title_case(text):
    """Design spec 1.9.0, 10.1: English headings in Title Case (the same rule as src/Titles.cs)."""
    words=text.split(' ')
    for i,word in enumerate(words):
        core=word.strip('()“”",?!…:.\'')
        if not core or not any(c.isalpha() for c in core) or core.startswith('&') or any(c.isdigit() or c in './\\_@#' for c in core) or (core[0].islower() and any(c.isupper() for c in core)) or any(c.isupper() for part in core.split('-') for c in part[1:]):continue
        edge=i in (0,len(words)-1) or words[i-1] in ('·','›','–','/','&amp;') or words[i-1].endswith(':') or word.endswith(':') or words[i+1] in ('·','›','–','/','&amp;')
        parts=core.split('-');parts=[p[:1].upper()+p[1:] if (n==0 and edge) or p not in SMALL else p for n,p in enumerate(parts)]
        words[i]=word.replace(core,'-'.join(parts),1)
    return ' '.join(words)
def english_headings(page):
    page=re.sub(r'(<h[1-3]>)([^<]*)(</h[1-3]>)',lambda m:m[1]+title_case(m[2])+m[3],page)
    return re.sub(r'<nav>.*?</nav>',lambda n:re.sub(r'(">)([^<]*)(</a>)',lambda m:m[1]+title_case(m[2])+m[3],n[0]),page,count=1,flags=re.S)
def create(root,final=False):
    root=Path(root);meta=json.loads((root/'Source/release/release.json').read_text(encoding='utf-8-sig'));out=root/'Portable/Manual';migrate(root,out);out.mkdir(parents=True,exist_ok=True)
    display=html.escape(meta['display'])
    def optional(name):return (out/'images'/name).exists()
    lang=['en']
    # German pages use name-de.png when it was captured, otherwise the English picture
    def local(name):
        de=name[:-4]+'-de.png'
        return de if lang[0]=='de' and name.endswith('.png') and optional(de) else name
    # Screenshots are captured at 192 DPI (2x) and shown in their original size, never enlarged.
    def size(name):
        data=(out/'images'/name).read_bytes();w,h=struct.unpack('>II',data[16:24]);at=data.find(b'pHYs')
        ppm=struct.unpack('>I',data[at+4:at+8])[0] if at>0 else 3780
        # the first run of a release still sees the pictures of the previous one; only the run after the capture is strict
        if final and abs(ppm-7559)>5:raise SystemExit(f'Manual image {name} is not captured at 192 DPI (2x)')
        return f'width="{round(w*3780/ppm)}" height="{round(h*3780/ppm)}" '
    def fig(name,caption,wide=False):
        if not optional(name):return ''
        name=local(name)
        cls=' class="wide"' if wide else '';img=' wide' if wide else ''
        return f'<figure{cls}><a href="images/{name}"><img class="shot{img}" {size(name)}src="images/{name}" alt="{html.escape(caption)}"></a><figcaption>{caption}</figcaption></figure>'
    def group(cls,*items):
        present=[i for i in items if optional(i[0])]
        return f'<div class="{cls}">'+''.join(fig(*i) for i in present)+'</div>' if present else ''
    def page():
        whisper=group('pair',('whisper-main.png','Whisper: the output is clearly marked as an English translation.'),('whisper-settings.png','Window, pause boundary and CPU threads belong to the Whisper model.'))
        dictation_shots=group('trio',('dictation-recording.png','While you speak: level, live text and the buttons ✕ ✎ ⏎.'),('dictation-menu.png','After ✎ or the prompt shortcut: choose a prompt by click or number.'),('dictation-countdown.png','The result is ready: 3 · 2 · 1, then it is pasted.'))
        return f'''<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>tka-Scribe · Manual</title><style>{CSS}</style></head><body><header>{LOGO}tka-Scribe <span>· Introduction &amp; Manual · works offline</span></header><main>

<div class="hero">{LOGO.replace('width="26" height="26"','width="72" height="72"')}<div class="eyebrow">Local transcription · Windows · Portable</div><h1>tka-Scribe</h1><div class="build">{display}</div>
<p class="lead">Transcribe conversations. Summarize meetings. Dictate anywhere. Right on your computer.</p>
<p>tka-Scribe listens to your microphone and to the sound your computer plays, writes down what is said and, if you like, summarizes and translates the meeting as it goes. With a shortcut you can also dictate into any program. Everything runs locally: audio, text and images never leave your computer.</p>
<p><a class="button" href="#start">Get started in 5 minutes</a><a class="button ghost" href="#workflow">How a meeting works</a><a class="button ghost" href="#dictation">Dictation</a></p>
<div class="cards"><div class="card"><h3>Meetings</h3><p>Live transcript of microphone and computer audio, with speakers, a running summary and a translation column.</p></div>
<div class="card"><h3>Dictation</h3><p>Press a shortcut in any program, speak, and the text appears at the cursor, as spoken or rewritten by a prompt.</p></div>
<div class="card"><h3>Files</h3><p>Transcribe recordings and videos you already have, with speakers and an optional summary.</p></div></div></div>

<nav><a href="#name">Why “Scribe”</a><a href="#workflow">How it works</a><a href="#start">Get started</a><a href="#views">Simple / Extended</a><a href="#window">The window</a><a href="#accuracy">Accuracy</a><a href="#summary">Meeting Summary</a><a href="#translation">Translation</a><a href="#transcribe">Transcribe files</a><a href="#dictation">Dictation</a><a href="#speakers">Speakers</a><a href="#additional-info">Additional information</a><a href="#screens">Screens</a><a href="#models">Models</a><a href="#settings">Settings</a><a href="#files">Files</a><a href="#faq">Help</a><a href="#technical">Technology</a><a href="#helper">Helper</a><a href="#terms">Terms</a><a href="#limits">Limits</a></nav>

<section id="name"><h2>Why “Scribe”?</h2>
<p>A scribe is a person who writes for others: in earlier times scribes copied texts, kept records, wrote letters and took down what was said at councils and courts. Many people could not write themselves, so the scribe turned spoken words into lasting text.</p>
<p>tka-Scribe does this job on your computer. It writes the transcript of a meeting, summarizes it as it goes and translates it into a second language. With dictation it takes down what you say in any program, cleans it up and turns it into an e-mail or a short message in your style. Like a good scribe it stays discreet: everything is written locally, and nothing leaves your computer.</p></section>

<section id="workflow"><h2>How a meeting works</h2>
<p class="intro">Start, let it run, read afterwards. The app works in the background; you do not have to take notes.</p>
{fig('diagram-meeting.png','From sound to text: both sources go to the local transcription model; the transcript feeds the summary, the translation and the saved files.',True)}
<ol class="steps"><li><strong>Choose the sources:</strong> microphone for your voice, computer audio for everyone you hear through the computer.</li>
<li><strong>Start recording:</strong> the transcript grows paragraph by paragraph, each with its time, source and speaker.</li>
<li><strong>Read along:</strong> open the summary on the left or the translation on the right whenever you like.</li>
<li><strong>Stop:</strong> the app finishes the last paragraphs, compares the voices once more and saves everything in one folder.</li></ol>
<div class="example"><h3>Example</h3>
<p>You join a video conference about quarterly planning in which slides are shown. You enter “Quarterly planning” as the topic, keep microphone and computer audio ticked, click the monitor symbol of the display that shows the slides and press Start recording.</p>
<p>During the call you read the running summary on the left, for example what was decided and what is still open. Afterwards you open the folder: it holds the recording, the transcript, the summary and a video of the slides shown, all with the date, time and “Quarterly planning” in their names. Nothing was uploaded to a cloud.</p></div></section>

<section id="start"><h2>Get started in 5 minutes</h2>
<p class="intro">No installation is needed; a writable folder is enough. From GitHub you can also take the installer (<code>tka-Scribe-v…-Setup-x64.exe</code>, Setup in English or German): it installs to C:\\Program Files\\tka-Scribe (Windows asks once for administrator rights) and keeps your settings, glossary, recordings and models in %LOCALAPPDATA%\\tka-Scribe.</p>
<div class="split"><div><ol class="steps">
<li><strong>Unpack:</strong> extract the ZIP completely into a writable folder. <code>Portable</code>, <code>Source</code> and <code>Manual</code> sit side by side. You can move the folder later.</li>
<li><strong>Start:</strong> open <code>Portable/tka-Scribe.exe</code>. Python or a developer SDK is not needed. With the download from GitHub (installer or <code>…-Portable-x64.zip</code>, program without models) the app first offers the included models: click <strong>Download now</strong> (4.5 GB, checked by SHA-256; the app can be used meanwhile).</li>
<li><strong>Choose sources:</strong> <strong>Microphone</strong> for your voice, <strong>Computer audio</strong> for everything the computer plays (conference, video). Pick the device in the list below each source or keep <em>Windows default device</em>.</li>
<li><strong>Record:</strong> click <strong>Start recording</strong>. On the very first start the app loads the models and measures the speed once; this can take a few minutes.</li>
<li><strong>Stop:</strong> click <strong>Stop</strong> and wait until the status line shows “Ready”.</li></ol>
<p>Designed for Windows 11 (x64). The app chooses automatically between the CPU and the graphics card (Vulkan). The models use several GB of disk space.</p></div>
{fig('main-light.png','The Extended view with the summary column open (sample text).')}</div></section>

<section id="views"><h2>Simple and Extended view</h2>
<p class="intro">The program starts in the <strong>Simple</strong> view: transcribe and translate, nothing else. Switch with the two buttons at the top right of the header.</p>
<div class="split"><div><table><tr><th>View</th><th>What you see</th></tr>
<tr><td>Simple</td><td>The <strong>Start recording</strong> button (Pause and Stop appear while recording), the two sources with their device lists and level, the transcript with its tools (translation and language, text size, copy, <strong>AC</strong>, folder), the status bar with the model chips and the footer. Speakers are labelled Speaker 1, 2, 3 …</td></tr>
<tr><td>Extended</td><td>Everything the Simple view has, plus Summary, Screens, the topic suffix, file transcription, the accuracy quick choice, speaker names and all settings pages.</td></tr></table>
<p>Switching only changes what is visible; nothing that runs is stopped. Both views share the same minimum width, so the window does not grow when you switch. A running Summary or Screens recording is named in the footer of the Simple view. The program remembers the view and whether the translation was on. Speakers can be named only in the Extended view.</p></div>
{fig('main-simple-light.png','The Simple view (sample text).')}</div></section>

<section id="window"><h2>The window at a glance</h2>
<p class="intro">From top to bottom. Every symbol has a tooltip; everything can be used with Tab and Space.</p>
<table><tr><th>Area</th><th>What it is for</th></tr>
<tr><td>Header</td><td>On the left the logo: it opens this manual (also <kbd>F1</kbd>). On the right: <strong>Simple / Extended</strong>, right beside it the folder with the small stack (opens the transcript folder with all recordings, in both views), the magnifier (<a href="#files">searches all meetings</a>; Ctrl+F in both views), <strong>Transcribe files</strong> (audio and video files), <strong>Settings</strong> and quit (power button).</td></tr>
<tr><td>Control row</td><td>From left to right: <strong>Summary</strong> (show or hide the summary), the <strong>monitor symbols</strong> (one per connected display, at most four, each with its number; pointing at one shows the number in the middle of that display; a click records images of that display, the symbol turns blue and the number of the display appears on it for a moment), <strong>Topic suffix</strong> (a subject added to all file names; ✕ clears it; a recording stopped without one is offered a suffix afterwards), then Start recording, Pause/Resume, Stop and the status.</td></tr>
<tr><td>Sources</td><td>Two cards: microphone and computer audio, each with device choice and level display (a fine line that swings with the sound and lies flat in silence, over pale bars that are highest in the middle). While a recording runs and the summary column is closed, the cards shrink to one line and the transcript gets the room; the device can be changed again after Stop. The two sources are recorded separately, so you can see which side spoke; who exactly spoke is shown by <a href="#speakers">speaker recognition</a>.</td></tr>
<tr><td>Transcript tools</td><td><strong>A−/A+</strong> change the font size, the copy symbol copies everything (selected text is copied without time stamps), <strong>AC</strong> (all clear, as on a calculator) starts a new meeting: it stops and saves a running recording, then clears transcript, translation and summary; saved recordings are kept. The open folder opens the folder of the current transcript. New text is followed automatically; <strong>Jump to latest</strong> appears only after you have scrolled up.</td></tr>
<tr><td>Summary column</td><td>On the left of the transcript, see <a href="#summary">Meeting Summary</a>. Drag the divider (or move it with the arrow keys; double-click resets it).</td></tr>
<tr><td>Status bar and footer</td><td>The model chips: <strong>Transcription</strong>, <strong>Translation</strong> (only while the translation is on) and, at the foot of the summary column, <strong>Summary</strong>. The dot in a chip shows whether the model is in memory: in the primary colour (dark blue or dark petrol) the model is installed but not loaded, in orange or amber it is loaded, grey means not installed. In the Extended view the right end of that row shows the load of this PC: CPU, GPU, SSD and RAM, each with a short curve of the last minute, in the same line as the chips; a click opens the Windows Task Manager. If a model name is too long for the line, it is shortened in the middle (for example Whisp…Turbo); point at it to see the full name. The small figure of <a href="#helper">Scribe Helper</a> walks at the top right before the Simple/Extended switch, on the line below the header. Below: what runs in the background, with a turning circle while work is in progress, and the version (a click opens the changelog) with <strong>Check for updates</strong> beside it (see <a href="#files">Update</a>).</td></tr></table>
<h3>Two window layouts</h3>
<p>In Settings › General, <strong>Window layout</strong> offers <strong>Mosaic · cards</strong> (default, described above) and <strong>Sheet · one page</strong>. The sheet has a sidebar on the left with the meeting, files, search, dictations, settings and this manual, and one single page beside it; the models, the load display and the status stand below it on the window background. These areas open inside the page instead of in a window of their own, and <kbd>Esc</kbd> leads back to the meeting. Both layouts have the same functions and work with every color scheme. You can switch during a recording; nothing is stopped.</p>
{fig('main-sheet-light.png','The same window in the layout "Sheet" (sample text).',True)}
<h3>Tray and taskbar</h3>
<p>A right click on the app's symbol in the notification area (tray) or on its taskbar button offers <strong>Start recording</strong>, <strong>Start recording with Screens</strong>, <strong>Start recording with Screens and Summary</strong>, <strong>Pause / resume</strong> and <strong>Stop recording</strong>; the tray also has <strong>Toggle Screens</strong> (all displays on or off) and the <strong>Dictation History</strong>. A recording started there first asks for its topic suffix in a small window next to the taskbar: Enter continues, an empty field means no suffix, Esc cancels. While a recording runs, a small amber dot sits on the taskbar button and the tray icon.</p>
<h3>Window position and quitting</h3>
<p>The window opens where you closed it, with the same size; if that monitor is gone, on the main monitor. Settings, this manual, the changelog, the speaker names and the other windows of the app open beside the button you clicked, always on the monitor of the main window. The <strong>X</strong> hides the app in the tray and a running recording continues; double-click the tray symbol to bring it back. The power button quits the app once open files are finished; <strong>Cancel &amp; exit</strong> stops immediately and can lose unfinished results.</p></section>

<section id="accuracy"><h2>Transcription accuracy and level</h2>
<p class="intro">A few switches decide how carefully the speech is transcribed.</p>
<ul><li><strong>Fast · Balanced · Accurate:</strong> with the Parakeet models the Extended view has this quick choice above the transcript. The model stays the same, only the accuracy changes. Accurate transcribes every finished paragraph once more in one piece; the text may be replaced a few seconds after it appeared. It applies from the next recording.</li>
<li><strong>Level adjustment</strong> (on by default) slowly raises quiet and lowers loud sources for the transcription; the saved audio is not changed.</li>
<li><strong>Remove loudspeaker echo from the microphone</strong> (on by default) removes what your loudspeakers play from the microphone, so the other side is not transcribed a second time as your speech. It works while both sources record, needs a few seconds to adjust and changes nothing with headphones.</li>
<li><strong>Offer to record when a call starts</strong> (on by default): when Microsoft Teams, Zoom, Webex, Slack, Skype or GoTo Meeting starts using a microphone, a small notice at the bottom right of the screen offers <em>Start recording</em> (it asks for the topic first). When the call ends during a recording, a notice offers <em>Stop recording</em>. Nothing starts or stops by itself, and calls in a web browser are not detected. Let the other participants know that you record.</li>
<li><strong>Lock and sleep:</strong> while recording or transcribing files the PC does not go to sleep by itself (<em>Settings › Recording › Keep the PC awake while recording</em>, on by default). The screen may go dark; on battery it stays on, because Windows would otherwise go to sleep after a few minutes. Closing the lid, the power button and Sleep in the Start menu still put the PC to sleep: nothing is recorded then, and the recording continues by itself afterwards. Locking the PC does not interrupt a recording. The transcript shows a <em>Recording note</em> for that span, for example that the PC slept from 10:21 to 12:35. No silent MP3 parts are written for the sleep phase.</li>
<li><strong>No transcript:</strong> when the recognition does not answer for a while, the window shows <em>● No transcript</em> instead of <em>● Live</em>, and a notice offers <em>Restart recognition</em>. The audio is recorded all the time; the missing part can be transcribed later from the MP3 with <em>Transcribe files</em>.</li>
<li><strong>Unexpected end:</strong> if the app ends by a fault during a recording, it starts again by itself, saves the recording up to then and records on with the same sources in a new folder. A notice says so.</li>
<li><strong>Little disk space:</strong> a notice appears when less than 1 GB is free on the drive of the transcript folder.</li></ul>
<p>In every menu the default is marked <em>(default)</em>.</p></section>

<section id="summary"><h2>Meeting Summary: the running summary</h2>
<p class="intro">A local AI model writes a summary at regular intervals, taking the earlier course of the meeting into account.</p>
<div class="split"><div>
<ol class="steps"><li>Click <strong>Summary</strong>: the <strong>Summary Options</strong> and, below them, the summary open on the left.</li>
<li>Switch <strong>Auto</strong> on if a section should be written automatically after each interval. Off (default) means: only on request.</li>
<li><strong>Rebuild all</strong> summarizes the whole transcript so far again and replaces the earlier sections, at any time and also after Stop.</li>
<li><strong>Cancel</strong> stops a summary in progress; finished sections are kept.</li></ol></div>
{fig('summary-menu-light.png','The summary model menu: downloaded models on top, the ones not yet downloaded below.')}</div>
<table><tr><th>Option</th><th>Meaning</th></tr>
<tr><td>Language</td><td><strong>Auto</strong> (default) writes in the language in which most of the meeting was spoken; it is detected offline. You can also pick a fixed language.</td></tr>
<tr><td>Every … min</td><td>Interval between summaries, 0.5 to 30 minutes, plus processing time.</td></tr>
<tr><td>Model</td><td>The chip at the foot of the summary column. Four levels: <strong>fast</strong> (Qwen3.5 2B, 1.3 GB, included), <strong>medium</strong> (Qwen3.5 4B, 2.7 GB, good for dictation prompts), <strong>balanced</strong> (Qwen3.5 9B, 5.7 GB, recommended) and <strong>high quality</strong> (Qwen3.6 35B-A3B, 17.7 GB, about 16 GB RAM); also the large ternary model <strong>Ternary Bonsai 2.5 27B</strong> (7.7 GB, slow on the CPU, better with a GPU). Clicking a model that is not downloaded starts its download.</td></tr>
<tr><td>Own instruction</td><td>Settings › Meeting Summary sets how the summary is written, for example “bullet points only” or “open questions only”.</td></tr></table>
<p class="tip"><strong>Measured</strong> on the development PC (16 cores, 4 threads, one German test conversation): first interval 23 s (fast), 84 s (balanced), 85 s (high quality); peak RAM 1.7 / 5.8 / 15.5 GB. Quality ratings are estimates.</p>
<p>If the summary model was deleted, the column shows “No model selected · Summary is not possible” until you download and choose one. The transcript is not affected.</p></section>

<section id="translation"><h2>Translation: the transcript in a second language</h2>
<p class="intro">A second column next to the transcript shows every finished block translated into a language you choose.</p>
<div class="split"><div>
<ol class="steps"><li>Click the <strong>translation symbol</strong> (a character and an A) above the transcript. The transcript widens and shows two columns: the original on the left, the translation on the right.</li>
<li>Choose the <strong>output language</strong> beside the symbol (English, German and ten more). Changing it translates everything shown so far again.</li>
<li>The model <strong>TranslateGemma 4B</strong> is included. It loads when the recording starts (or when you open the column) and its chip appears in the status bar. The larger <strong>TranslateGemma 12B</strong> (7.3 GB, about 9 GB RAM) translates more accurately but more slowly: click the chip, then the 12B card to download it, and once more to use it (or Settings › Translation model).</li>
<li>Click the symbol again to close the column; the chip disappears.</li></ol></div>
{fig('main-simple-translation.png','The Simple view with the translation column.')}</div>
<ul><li>A block is translated when it is finished; the language of each block is detected automatically, and a block already in the output language is shown unchanged.</li>
<li>Everything runs offline at low priority. Measured on the development PC: about 2 to 3 seconds for a sentence, about 6.5 seconds for a paragraph of 300 characters. A slower PC translates later; the footer shows how many blocks are waiting. A block holds at most about three sentences, also when one person speaks for a long time, so its translation follows soon after; the transcription always goes first.</li>
<li>The translation is saved in its own text file beside the transcript (<code>…translation-German.txt</code>); additional information is included untranslated. Stop translates everything still waiting first; AC skips this.</li>
<li>Two thin bars under the text show what is waiting: audio for transcription (left) and blocks for translation (right).</li></ul></section>

<section id="transcribe"><h2>Transcribe audio and video files</h2>
<p class="intro">For recordings you already have: a phone memo, a conference recording, a video.</p>
<ol class="steps"><li>Click <strong>Transcribe files</strong> in the header or drop files into the window. MP3, WAV, M4A, FLAC, OGG, MP4, MKV, MOV, WEBM and other common formats work.</li>
<li>Choose the transcription model, whether speakers should be labelled and whether a summary should be written (with its model). Under <strong>Save transcripts in</strong> choose the transcript folder (default), the folder of each original file or another folder; the choice is kept.</li>
<li>Click <strong>Start</strong>. The window shows the progress per file; <strong>Cancel</strong> stops it. Every file gets its own folder named like a recording, with the transcript and, if chosen, the summary.</li></ol>
<p>The models chosen here apply only to this job. While a recording runs or the window is open, no second recording can be started.</p></section>

<section id="dictation"><h2>Dictation anywhere</h2>
<p class="intro">Speak instead of typing, in any program: the text appears where the cursor is.</p>
{fig('diagram-dictation.png','A dictation: speak, then paste the text as it is (⏎) or let a prompt rewrite it first (✎).',True)}
{dictation_shots}
<h3>The three buttons</h3>
<table><tr><th>Button</th><th>What it does</th></tr>
<tr><td>✕ or <kbd>Esc</kbd></td><td>Cancels at any time. While speaking, transcribing, in the menu and while a prompt runs nothing is pasted or saved; during the countdown the result stays in the clipboard.</td></tr>
<tr><td>✎ Prompt</td><td>Ends the recording and opens the prompt menu instead of pasting, so a plain dictation can still become an e-mail or bullet points. It is shown only in a plain dictation; the prompt shortcut opens the menu anyway.</td></tr>
<tr><td>⏎ Paste</td><td>Ends the recording and pastes the text, like pressing the shortcut again. In the prompt menu it pastes the text without a prompt, in the countdown it pastes at once.</td></tr></table>
<h3>Step by step</h3>
<ol class="steps"><li><strong>Dictate:</strong> press <kbd>Ctrl+Space</kbd>, speak, press it again (or hold the keys while speaking). The small window at the bottom of the screen appears at once; the short start sound plays as soon as the microphone really records, so everything you say after it is kept. On many devices this takes up to about a second (Bluetooth headsets up to about 2 seconds). After a dictation the microphone stays open for five minutes, so the next one starts at once (<em>Keep the microphone open after a dictation</em> in Settings › Dictation changes or switches that off; <em>Keep the microphone open for an instant start</em> keeps it open all the time). While it is open, Windows shows the microphone as in use and a Bluetooth headset stays in its call mode; audio outside a dictation is discarded at once. While it records, a small dot in the second colour of the scheme (amber in Petrol/Amber, blue in Orange/Blue) shows on the left, beside the same voice line as in the main window, followed by the transcribed text: new words fade in softly, older ones glide out on the left, and a very pale light travels slowly behind the window the whole time. After Stop the line runs evenly while the text is computed; a second sound marks the end. When animations are switched off in Windows, words appear at once and the line does not travel.</li>
<li><strong>Paste:</strong> the text is pasted where the cursor is; the clipboard gets its former content back (text, pictures, files).</li>
<li><strong>Or rewrite:</strong> press <kbd>Ctrl+Alt+Space</kbd> instead, or click ✎. Pick a prompt by click or number, for example “polite e-mail” or “short Teams message”; <kbd>0</kbd> pastes the text as spoken.</li>
<li><strong>Watch the progress:</strong> while the summary model rewrites, a progress bar and “about N s left” show how long it will take, estimated from the length of your dictation and the prompt.</li>
<li><strong>Countdown:</strong> 3 · 2 · 1 with a tick each second; click into the right place in time. <kbd>Enter</kbd> pastes at once. Without a window that takes text, the result stays in the clipboard.</li></ol>
<h3>Good to know</h3>
<ul><li><strong>Correct spelling (option):</strong> Settings › Dictation › “Correct spelling and misheard words” lets the summary model fix spelling, punctuation and obviously misheard words; glossary terms count as correct. Nothing is reworded. Off by default; the progress bar shows this step too.</li>
<li><strong>During a recording:</strong> dictation also works while a meeting is recorded. The microphone of the recording pauses while you dictate; a recording note marks the span.</li>
<li><strong>Follows your screen:</strong> the small window appears on the monitor you are working on and moves with you.</li>
<li><strong>Hesitation sounds</strong> such as “äh”, “ähm”, “uh” and “hm” are removed from the text (on by default). Real words such as “also” or “um” stay.</li>
<li><strong>Space and Enter:</strong> optionally a space follows the pasted text, so the next dictation continues the sentence, and Enter is pressed afterwards to send a chat message at once. Enter can be switched on for plain dictation and for each prompt separately (the ⏎ box next to the prompt).</li>
<li><strong>Quiet loudspeakers:</strong> optionally the loudspeakers are muted while you speak and switched on again at the end. Not during a meeting recording, whose computer audio is being recorded.</li>
<li><strong>Silent microphone:</strong> if the microphone delivers only silence for six seconds (muted, unplugged or the wrong device), the small window says so; the notice disappears as soon as sound arrives (microphones with noise suppression are silent in pauses) instead of returning an empty result.</li>
<li><strong>Settings › Dictation:</strong> the shortcuts (with a check whether they are free), toggle or hold, the sounds, the countdown (off, 2, 3 or 5 seconds), up to six prompts and a description of your writing style (greeting, formal or informal address, tone, sentence length, emojis) that “in my style” follows.</li>
<li><strong>History:</strong> every dictation is saved with its audio, text and result in the folder <code>Dictations</code>. Settings › Dictation History lists them: play, copy again, or rewrite with another prompt. Settings › Dictation › Dictation History can delete dictations after 7, 30, 90 or 365 days or keep only the newest 50, 200 or 1,000 (default: keep everything).</li>
<li><strong>Memory and speed:</strong> Settings › Prompts &amp; Style decides how long the models stay ready after a dictation: right away (unloaded), after 5 to 60 minutes (default 10) or never. Meanwhile the summary model stays loaded and a transcription model is kept ready for the next dictation, so its text appears at once; with “never” one is also prepared shortly after the program starts. Audio is never lost while a model loads: it is kept and transcribed once the model is there.</li>
<li>Dictation uses the transcription model and runs entirely on this PC. While it runs, the program icon turns amber.</li></ul></section>

<section id="speakers"><h2>Speaker recognition</h2>
<p class="intro">Who is speaking: paragraphs are labelled <em>Speaker 1</em>, <em>Speaker 2</em>, and so on, on both channels.</p>
{fig('diagram-speakers.png','From a paragraph to a learned voice: names are only suggested and used after you confirm them.',True)}
<ul><li><strong>Live:</strong> every finished paragraph is compared with the voices heard so far, on both channels together, so the same person is the same speaker on either channel. This runs at low priority and does not slow down the transcription.</li>
<li><strong>After Stop:</strong> all voices are compared once more with the knowledge of the whole meeting, and the labels are corrected before saving.</li>
<li><strong>Blocks per speaker:</strong> with the Parakeet models (word times) a paragraph in which the speaker changes is cut into one block per speaker, in the pause between two words. Each voice needs about three seconds; overlapping speech cannot be separated. Whisper and Nemotron keep one label per paragraph.</li>
<li><strong>Names:</strong> the person symbol next to the copy symbol opens one box per speaker. A typed name replaces “Speaker n” everywhere, also for everything said before.</li>
<li><strong>Known voices:</strong> when a voice sounds like one you named earlier, its name appears in grey. It is used only after ✓; ✕ dismisses it. <strong>▾</strong> beside a box lists the people with a saved voice.</li>
<li><strong>Same person, different sound:</strong> a voice sounds different far from the microphone, close to it, through a headset or through the computer audio, and is then sometimes not recognised. Choose the known person with ▾ anyway: after Stop the new sound is learned as another <em>variant</em> of that person (up to six), and the person is recognised in both situations from then on. If one person was already saved twice, click <strong>Merge into …</strong> beside the profile in Settings › Speakers and choose the person it belongs to (the most similar voice is listed first). Every learned stretch and sample moves over and the voice print is computed again; this cannot be undone.</li>
<li><strong>Voice profiles:</strong> Settings › Speakers shows each person as a row with a short description (for example “low · calm · warm”) and six small scales: pitch, melody, timbre, pace, pauses and clarity. <strong>Details</strong> opens a radar chart, the profile quality and every stretch of speech the voice was learned from, most with a clip to listen to; ✕ removes a stretch that does not belong to the person. With three or more people a table compares every pair of voices.</li>
<li><strong>Switch off:</strong> Settings › Speakers › “Recognize speakers”. The file window has the same option.</li></ul>
<p class="note"><strong>Limits:</strong> the labels are an aid, not proof. Very short remarks, overlapping speech, more than about six people and similar voices are recognized less reliably. The voice model was trained on English speech; accuracy on real German meetings has not been measured. Every saved transcript and summary notes that speaker recognition is experimental.</p></section>

<section id="additional-info"><h2>Additional information: text and screenshots for the transcript</h2>
<p class="intro">For names, numbers and terms that were shown or written but not spoken clearly, for example a business card, an agenda or a chat line.</p>
<ul><li><strong>Where:</strong> in the <strong>Extended</strong> view the card <strong>Additional information</strong> sits below the transcript over its full width with a fixed, small height (it does not grow with the window), so it never covers the transcript. It starts folded to its title line and opens again only if it was open when you last used it; its title folds and unfolds it; in a very low window it shows only its title line by itself. Paste with <strong>Ctrl+V</strong>, drop image files on it, or type a note and press <strong>Enter</strong>; the entries appear as one-line tiles side by side and scroll sideways.</li>
<li><strong>In the transcript:</strong> every entry becomes part of the transcript at the time you added it. In the window it is a small grey box with time, name, a small picture of the screenshot and four lines of its text; <strong>Show all</strong> unfolds the whole text.</li>
<li><strong>Add:</strong> paste text or a screenshot with <kbd>Ctrl</kbd>+<kbd>V</kbd>, or type a note and press <kbd>Enter</kbd>. <strong>✕</strong> removes one; for ten seconds the status line offers <strong>Undo</strong> (also <kbd>Ctrl</kbd>+<kbd>Z</kbd>).</li>
<li><strong>Text in screenshots</strong> is always recognized at once and locally (the screen-text engine).</li>
<li><strong>Saved and copied with the transcript:</strong> the transcript file and <strong>Copy entire transcript</strong> contain each entry at its time, between two lines and marked <em>ADDITIONAL INFORMATION · TEXT</em> or <em>· SCREENSHOT (OCR)</em>, with a note that the text was not spoken but added as material (or recognized in an added screenshot), so a later reading does not take it for speech. The screenshots themselves are kept in the subfolder <code>Add. Info</code> of the meeting folder. The entries also help the summary with names and terms.</li>
<li>The entries belong to the current meeting: what is added before Start stands at the top of the next recording, what is added after Stop at its end; <strong>AC</strong> or the next Start after a saved recording begins empty.</li></ul></section>

<section id="screens"><h2>Capture the screen as well</h2>
<p class="intro">Useful when slides, tables or chats are shown that are not spoken.</p>
<div class="split"><div>
<ul><li><strong>Switch on:</strong> in the control row there is one small monitor symbol per connected display (at most four), grey by default, with the number of the display inside. Pointing at a symbol shows its number in the middle of that display, so you see which one a click would choose. Click the displays you want to record, before or during a recording: the symbol turns blue and the number of that display appears in its middle for a moment, so you see which screen is recorded. Any combination works; a second click switches a display off again.</li>
<li><strong>What happens:</strong> every 15 seconds an image of each chosen display is saved, but only if something changed.</li>
<li><strong>Screen text:</strong> the visible text is read locally (OCR) and stored as <code>&lt;name&gt;.screen-ocr.txt</code>. New text of a screen also appears in the transcript at its time (grey box <em>Screen text · Screen n</em>; in the transcript file and copies a block <em>SCREEN TEXT · SCREEN n (OCR)</em> with the note that it was not spoken). It joins the summary as an additional source, never as a spoken statement.</li>
<li><strong>Video:</strong> after Stop the images become an H.265 video with the same name.</li>
<li><strong>Save space:</strong> optionally the single images are deleted once the video is finished.</li></ul></div>
{fig('screen-settings.png','Settings › Screens: interval, quality, video, screen text.')}</div>
<p class="note"><strong>Note:</strong> screen images can show confidential content of other windows. They do not leave your computer but are stored unencrypted in the recording folder.</p></section>

<section id="models"><h2>Models: which one for what?</h2>
<p class="intro">Models are chosen with the chips at the bottom of the window. The dot shows the state (green ready, amber loading, grey not installed); a click opens the list: installed models first, then the ones to download, each with quality, speed and size.</p>
<div class="split"><div>
<table><tr><th>I want …</th><th>Then I use …</th></tr>
<tr><td>German and English in the original language</td><td><strong>Parakeet Ultra</strong> (default, 25 languages, included).</td></tr>
<tr><td>Everything in English</td><td><strong>Whisper Medium</strong> (more accurate) or <strong>Whisper Base</strong> (smaller, faster). Both translate into English.</td></tr>
<tr><td>99 languages, original language</td><td><strong>Whisper Large v3</strong> (1.1 GB download): the largest model, keeps the original language; on the CPU usually slower than real time, a GPU helps.</td></tr>
<tr><td>30 languages, accuracy over speed</td><td><strong>Qwen3-ASR 1.7B</strong> (optional download, runs in chunks).</td></tr>
<tr><td>14 languages, high accuracy</td><td><strong>Cohere Transcribe 2</strong> (optional download, 2.4 GB, runs in chunks; a graphics card makes it much faster). German and English are included, Russian and Ukrainian are not.</td></tr>
<tr><td>The same 14 languages, smaller</td><td><strong>Cohere Transcribe 2 Nano</strong> (optional download, 0.5 GB): the small model of Cohere Transcribe 2, about a quarter of its size, so it loads faster and needs less memory. By Cohere's own figures it is a little less accurate than Cohere 2; not measured here.</td></tr>
<tr><td>Very small and fast, or a rare language</td><td><strong>TinyASR</strong> (optional download, about 30 to 40 MB per language package, 74 languages, original language, runs on the CPU). Under <strong>Languages …</strong> you choose the languages spoken in your meetings: only their packages are downloaded, and a package is loaded into memory when its language is heard for the first time. Choose only the languages you need, the detection is then more reliable. Its published accuracy is lower than that of the larger models.</td></tr>
<tr><td>Very low delay, technical terms</td><td><strong>Nemotron 3.5</strong> (streaming; uses the glossary while it listens).</td></tr>
<tr><td>The standard NVIDIA alternative</td><td><strong>Parakeet TDT v3</strong>.</td></tr></table>
<p>During a running or paused recording the transcription model is locked; press Stop first. The bars in the menu are rough relative guides; <em>About ratings &amp; exact model files</em> lists sources and exact variants.</p></div>
{fig('model-menu-light.png','The menu for choosing a transcription model.')}</div>
<h3>Downloading and deleting</h3>
<ul><li>Included: <strong>Parakeet Ultra</strong> (transcription), <strong>Qwen3.5 2B</strong> (summary), <strong>TranslateGemma 4B</strong> (translation) and a small speech detector for Whisper. All other models are optional downloads. Recommended: Parakeet Ultra or, very small and fast, TinyASR for the transcription, TranslateGemma 4B and, for summaries, Qwen3.5 9B. In Settings and in the model menus the model in use is at the top, then the recommended ones, then the other downloaded models; below a thin line those not downloaded yet, on a grey background; the badges say Active, Recommended and Included (comes with the app) or Installed (downloaded).</li>
<li><strong>Download:</strong> click a model marked “Not installed · click to download”. Pause keeps the partial file, Resume continues. Every file is checked by SHA-256. Only downloading needs the internet.</li>
<li><strong>Delete:</strong> the trash symbol asks with name and size. The default model and the transcription model in use cannot be deleted.</li>
<li>Updates leave existing models and settings unchanged.</li></ul>
{fig('models-settings.png','Settings › Models: one tab per kind of model, with download and delete.')}</section>

<section id="settings"><h2>Settings at a glance</h2>
<p class="intro">The gear button opens <strong>Settings</strong>: pages in four groups. Changes take effect with <strong>Apply</strong>.</p>
<table><tr><th>Group · page</th><th>What you set there</th></tr>
<tr><td><strong>Program</strong> · General</td><td>Color scheme <strong>A · Orange / Blue</strong> (default), <strong>B · Black / Grey</strong> or <strong>C · Teal / Amber</strong>, each Light, Dark or Windows setting; <strong>Window layout</strong> Mosaic (default) or Sheet, see <a href="#window">The window at a glance</a> (all schemes with a white or dark grey header; the title bar shows only the program name; the program icon has no background and uses only the colors of the scheme); <strong>Program language</strong> English or Deutsch: every text of the program, Scribe Helper and this manual, switched at once (a new copy starts in German on a German Windows, otherwise in English); start with Windows (off by default; starts in the tray without recording); check for updates automatically (once a day, off by default); the folder for transcripts, summaries and MP3; <strong>Spacing</strong> Normal or <strong>Compact</strong> (smaller gaps and rows in all windows, more room for the transcript; the default of a new copy); <strong>Copy diagnostics</strong> puts version, display settings and the last error lines on the clipboard, without transcripts or names, for example for an error report. <strong>Info</strong> at the bottom shows version, folders, all keyboard shortcuts and the licenses. All windows follow the text size set in Windows.</td></tr>
<tr><td><strong>Recording</strong> · Recording</td><td>Save TXT and MP3, length of the file parts, optional microphone high-pass, level adjustment and echo removal (they affect the transcription only, not the MP3), the offer to record when a call starts, and keeping the PC awake while recording.</td></tr>
<tr><td><strong>Recording</strong> · Meeting Summary</td><td>Overall summary after Stop and your own writing instructions.</td></tr>
<tr><td><strong>Recording</strong> · Speakers</td><td>Speaker recognition on/off, grey name suggestions, the voice profiles with their learned stretches and clips.</td></tr>
<tr><td><strong>Recording</strong> · Screens</td><td>Interval (2 s to 2 min), JPEG quality, screen text, video and its quality, optionally delete images after the video.</td></tr>
<tr><td><strong>Recording</strong> · Glossary</td><td>Your own terms and names, one per line, in <code>Portable/glossary.txt</code>. Nemotron uses them while it listens; with the other models the finished text of dictations, meetings and files is compared with them. <strong>Use the glossary</strong> at the top turns this off for everything; your terms stay saved.</td></tr>
<tr><td><strong>Dictation</strong> · Dictation</td><td>Shortcuts with a check whether they are free, their behaviour, hesitation sounds, space and Enter after pasting, muting the loudspeakers, sounds, the countdown and how long the history is kept.</td></tr>
<tr><td><strong>Dictation</strong> · Prompts &amp; Style</td><td>The six prompts of the menu (each with its own Enter switch), your writing style and when the summary model is unloaded.</td></tr>
<tr><td><strong>Dictation</strong> · Dictation History</td><td>Every dictation: play, copy text and result, rewrite with another prompt.</td></tr>
<tr><td><strong>Models</strong> · Transcription</td><td>The transcription model, its parameters, <strong>Processor</strong> (Auto, CPU, GPU) and <strong>Memory reservation</strong> (calculation steps of Parakeet and Nemotron, 16,384 by default; fewer steps reserve less memory, the text stays the same). <strong>Reset to defaults</strong> resets only the chosen model.</td></tr>
<tr><td><strong>Models</strong> · Summary</td><td>The model for summaries and dictation prompts, context size (8,192 tokens; 16,384 and 32,768 need more RAM), <strong>Processor</strong> (Auto means CPU here), <strong>Processing intensity</strong> and <strong>Thinking</strong> (off by default).</td></tr>
<tr><td><strong>Models</strong> · Translation</td><td><strong>Processor</strong> (Auto uses a Vulkan GPU when present, otherwise the CPU) and <strong>Processing intensity</strong>.</td></tr></table>
<p>The program, Scribe Helper and this manual are available in English (default) and German (Settings › General › Program language). Summaries and translations can be written in many languages.</p>
<div class="pair">{fig('settings.png','Settings: the pages in four groups, here General.')}{fig('summary-settings.png','Settings: local summary parameters (dark mode).')}</div></section>

<section id="files"><h2>Where are my files?</h2>
<p class="intro">Everything lies next to the application; nothing is installed or copied to a cloud.</p>
<h3>Search all meetings</h3>
<p>The magnifier in the header (Extended view) or <strong>Ctrl+F</strong> searches every saved meeting: transcripts, translations, summaries, screen text and topics. A meeting is found when all the words you type occur in one of its texts; words in quotation marks are searched as a phrase. The newest meetings come first, on the right you see the passages with the words marked. <strong>Open text</strong> and <strong>Open folder</strong> lead to the files. The search runs on this PC and changes nothing.</p>
{fig('search.png','Search all meetings: the meetings found on the left, the passages on the right.')}
<h3>Files and folders</h3>
<table><tr><th>File or folder</th><th>Contents</th></tr>
<tr><td>Portable/Transcripts</td><td>One folder per meeting, named from date, time and topic, with the length of the meeting at the end, for example <code>…_Atlas (75 min)</code> (added after Stop, once the files are complete). A recording of several parts has files ending in <code>_part1-3</code>, <code>_part2-3</code>, <code>_part3-3</code> (part n of all; while recording simply <code>_part1</code>, <code>_part2</code>); a recording of one part has no part number. Each part has <code>.mp3</code> (microphone left, computer audio right), the transcript <code>.txt</code> and translation <code>.txt</code> with the short name of the model at the end (for example <code>_ParakeetU.txt</code>, <code>.translation-German_TGemma4B.txt</code>), <code>.mp4</code> (screen video) and a small <code>.json</code>. Screenshots pasted into Additional information are kept in the subfolder <code>Add. Info</code>. The summary (<code>.summary.txt</code>), the screen text (<code>.screen-ocr.txt</code>) and the screen images (starting with <code>S_</code>, so they sort to the end) exist once per meeting. Dictations are kept in its subfolder <code>Dictations</code>.</td></tr>
<tr><td>Portable/tka-Scribe.json</td><td>Your settings. A damaged file is not overwritten but saved as <code>.corrupt-…json</code>.</td></tr>
<tr><td>Portable/glossary.txt</td><td>Your glossary.</td></tr>
<tr><td>Portable/voice-profiles.json</td><td>Voice prints of the speakers you named, with a short sample of each in <code>Portable/voice-samples</code>. Samples are recordings of real voices: treat them like your recordings.</td></tr>
<tr><td>Portable/models</td><td>The models.</td></tr>
<tr><td>Source</td><td>Source code and build guide. Not needed for using the app.</td></tr>
<tr><td>Manual</td><td>This manual.</td></tr></table>
<h3>Long recordings</h3>
<p>Recordings are cut into a new file part every 30 minutes by default (30 seconds to 120 minutes). A cut interrupts neither audio nor transcription, and every part stays in the folder of the meeting. Once the recording is saved, the parts are named as part n of all: <code>…_part1-2_ParakeetU.txt</code>, <code>…_part2-2_ParakeetU.txt</code>; a recording of one part keeps no part number (<code>…_ParakeetU.txt</code>). During recording, working files (about 230 MB per hour) lie in the folder of the meeting; after a crash the app restores them as MP3 at the next start.</p>
<p>If the speech recognition stops or hangs during a recording (for example after a graphics driver reset), the app starts it again, on the processor if the graphics processor failed; the audio recording goes on meanwhile, up to three minutes of audio wait and are transcribed afterwards, and a note in the transcript marks the place. A few seconds of the sentence that was being recognised may be missing. Only if it fails three times does the recording go on without transcript (“Audio only”).</p>
<h3>Updating and moving</h3>
<p><strong>Check for updates</strong> beside the version at the bottom right asks GitHub for the latest release of tka-Scribe (once a day by itself if you switch that on in Settings › General). A newer version is shown there in colour: click it to see what is new and choose <strong>Download and install</strong>. tka-Scribe downloads the Portable ZIP of the new release (the program, without models), checks it against its published SHA-256 checksum, closes (open files are finished first), replaces the Program folder and starts again. Not during a recording. Only the question to GitHub leaves the computer, no user data.</p>
{fig('update-available.png','A newer version is shown beside the version number at the bottom right.')}
{fig('update-window.png','Click it: what is new, then Download and install.')}
{fig('model-setup.png','First start of the GitHub download: choose Parakeet Ultra or TinyASR for the transcription; the models are downloaded once.')}
<p>An update replaces only the program; settings, glossary, recordings and models stay. With the full ZIP instead, close the app during the update. The folder can be moved at any time; only “Start with Windows” has to be switched on again. Version and build time appear at the bottom right of the window, in the changelog, here and in the ZIP names.</p></section>

<section id="faq"><h2>Frequently asked questions</h2>
<table><tr><th>Problem</th><th>Solution</th></tr>
<tr><td>“Windows did not allow tka-Scribe to start”</td><td>A protection rule blocked the program file: company rules, the antivirus program or a folder in which programs may not run. Extract the ZIP to a local folder (for example C:\\Tools\\tka-Scribe), look at Windows Security › Protection history or ask your IT department. Details: %LOCALAPPDATA%\\tka-Scribe\\launcher-errors.txt.</td></tr>
<tr><td>No text appears</td><td>Check that the source is ticked, the right device is chosen and the level meter moves. On the very first start loading and the speed check can take a few minutes. If the window shows <em>● No transcript</em>, click <em>Restart recognition</em> in the notice, or Pause and Resume.</td></tr>
<tr><td>Computer audio is missing</td><td>The device under <strong>Computer audio</strong> must be the one the meeting plays through. When in doubt choose “Windows default device”.</td></tr>
<tr><td>Where is “Clear all”?</td><td>It is the <strong>AC</strong> button in the transcript tools, next to the copy symbol.</td></tr>
<tr><td>“No model selected”</td><td>The summary model is not installed. Download and choose one with the Summary chip.</td></tr>
<tr><td>The summary is in the wrong language</td><td>With “Auto” the predominant language wins. Choose a fixed language and run <strong>Rebuild all</strong>.</td></tr>
<tr><td>Everything is in English</td><td>Whisper models always translate into English. For the original language choose Parakeet or Nemotron.</td></tr>
<tr><td>A dictation prompt takes long</td><td>The progress bar shows the estimate. The fast summary model is quickest; medium is a good balance for prompts.</td></tr>
<tr><td>“Memory is tight” in the status line</td><td>Before a model is loaded, the app compares its estimated memory need with the free memory of this PC. Close other programs or choose a smaller model in Settings › Models; the model cards also say when a model is large for this PC. Loading continues anyway, only more slowly.</td></tr>
<tr><td>It is slow</td><td>Models share CPU and RAM. Choose the fast summary level, a longer interval or a smaller context.</td></tr>
<tr><td>The app has vanished</td><td>It runs in the tray. Double-click the symbol or start the EXE again.</td></tr>
<tr><td>A Bluetooth device dropped out</td><td>The app tries to reconnect. Lost audio does not come back.</td></tr></table></section>

<section id="technical"><h2>For advanced users: Whisper and technology</h2>
<p class="intro">Background on the English translation models and the performance check.</p>
<ul><li>Whisper Medium (Q4_1) and Whisper Base (Q5_1) detect the source language and translate section by section into English. Medium uses sections of up to 6 s, Base 4 s. Whisper Large v3 (Q5_0) transcribes in the original language, in sections of up to 10 s.</li>
<li>A local Silero VAD speech detector checks before each translation whether speech is present; silence and markers like [BLANK_AUDIO] are discarded. Long or repeating output is re-checked once with a beam search.</li>
<li>On first use per model, PC and driver the app measures CPU and Vulkan variants with built-in artificial speech and remembers the fastest. If the GPU fails, the app falls back to the CPU. The result is stored under <code>Program/diagnostics</code>.</li>
<li>Larger windows give more context but more delay; more CPU threads share the computing power with Meeting Summary.</li></ul>
{whisper}</section>

<section id="helper"><h2>Scribe Helper: ask the app</h2>
<p class="intro">A small help chat for questions such as “How do I start the translation?” or “Wie mache ich aus dem Diktat eine E-Mail?”.</p>
<div class="split"><div><ul><li><strong>Open:</strong> click the small pixel robot (kept small so it does not distract; pointing at it shows only the hand cursor, no frame). It blinks now and then; about every half minute it walks slowly to the other end of its little line, shows a small speech bubble with a question mark that seems to come from its head, and waves. Once in a while it hops, looks around, wiggles its antenna, dozes off or dances; about every two minutes, in turn, it plays a special trick: it stumbles and dusts itself off, has a bright idea (a light bulb), scribbles a little note, kicks a ball, opens an umbrella against a rain cloud, beams itself to the other end and back, skips rope, chases a fly, waters a little plant until it flowers, throws a paper plane or plays a song on its guitar (only with Windows animations switched on). The chat opens right above the figure, inside the main window, so it stays with the window on its monitor.</li>
<li><strong>Ask:</strong> type a question and press <kbd>Enter</kbd>, or click one of the example questions. The answer appears as it is written; <strong>Stop</strong> or <kbd>Esc</kbd> stops it. <strong>✕</strong>, a second <kbd>Esc</kbd> or another click on the figure closes the chat; the next time it opens with a new, empty conversation. Follow-up questions such as “and in German?” refer to the previous answer.</li>
<li><strong>How it answers:</strong> the app looks up the fitting entries of its built-in help notes (an extended internal manual of short, checked answers) and the local summary model answers from them only, in the language of your question. The line under the input names the notes used. Nothing leaves your computer.</li>
<li><strong>Settings:</strong> the helper knows what is set on this PC (it reads the configuration file tka-Scribe.json), for example the dictation shortcuts, how often screen images are saved or how long a recording part is. When the answer is about a setting, <strong>Go to setting</strong> below it opens the settings on the matching page.</li>
<li><strong>Check the source:</strong> below each answer, <strong>Show the help note</strong> shows the checked note the answer comes from, as written.</li>
<li><strong>Small models:</strong> with a summary model of fewer than 6 billion parameters (Qwen3.5 2B, included, or 4B) the head of the chat says that mistakes are more likely; Qwen3.5 9B or larger answers more reliably.</li>
<li><strong>Without a summary model</strong> the best fitting help note is shown as it is. Questions that are not about the program get a short reply that the helper only answers questions about tka-Scribe, with a witty remark. Opening the helper loads the summary model (its chip at the bottom shows the state, like the other model chips); closing it unloads the model again unless the summary uses it.</li></ul></div>
{fig('helper-chat.png','Scribe Helper in the main window, above its figure, with a question, its answer and the help note it comes from (sample answer).')}</div>
<p class="note"><strong>Limits:</strong> the answers are AI text from the help notes. Measured with the included fast model (Qwen3.5 2B) on the development PC: first words after 3 to 7 seconds; the answers kept to the notes, but translated answers sometimes changed details. Whether the small model repeats the current setting values correctly was not measured. Show the help note gives the exact wording; the manual is the reference. The larger summary models were not checked for help answers.</p></section>

<section id="terms"><h2>Terms</h2>
<p class="intro">The same word means the same thing everywhere in the app, in the tray menu and in this manual.</p>
<table><tr><th>Term</th><th>Meaning</th></tr>
<tr><td>Start recording</td><td>Starts a meeting: audio, transcript and, if switched on, Screens and Summary. The button and the tray menu use the same words.</td></tr>
<tr><td>Transcription</td><td>Turning speech into text. The <strong>transcription model</strong> (Parakeet, Nemotron, Whisper …) does it; Settings › Models › Transcription chooses it.</td></tr>
<tr><td>Summary model</td><td>The local language model for the Meeting Summary and the dictation prompts; chosen with the Summary chip or Settings › Models › Summary.</td></tr>
<tr><td>Meeting Summary</td><td>The running summary of a recording, shown in the Summary column.</td></tr>
<tr><td>Translation model</td><td>TranslateGemma, which translates the transcript into the translation column.</td></tr>
<tr><td>Screens</td><td>Capturing the chosen displays during a recording (monitor symbols in the control row): screen images, screen text and an optional video.</td></tr>
<tr><td>AC · Clear all</td><td>The AC button clears the transcript and starts a new meeting.</td></tr>
<tr><td>Dictation History</td><td>All saved dictations with audio, text and result (Settings › Dictation History).</td></tr>
<tr><td>Speakers</td><td>Speaker recognition: who spoke when, as Speaker 1, 2, 3 … or a name.</td></tr>
<tr><td>Manual</td><td>This manual; the folder of the same name lies beside Portable.</td></tr>
<tr><td>Scribe Helper</td><td>The small figure walking at the top right, before the Simple/Extended switch: a help chat below it that answers questions about using the app.</td></tr>
<tr><td>Merge into …</td><td>Settings › Speakers: two profiles of the same person, recorded differently, become one person with several variants.</td></tr></table></section>

<section id="limits"><h2>Limits and privacy</h2>
<ul><li>Transcripts, summaries, translations and rewritten dictations are AI results and can render words, languages or facts incorrectly. Verify important statements against the original.</li>
<li>Audio, text, images and summaries do not leave the computer; the internet is only needed for model downloads and the update check (a request to GitHub without user data). Technical diagnostics contain metadata, no transcripts or audio. Recordings are nevertheless personal files.</li>
<li>The memory need of a model is an estimate (model file plus runtime and context), not a measurement; the warning is a hint, not a limit.</li>
<li>The dictation time estimate is a guide computed from the text length, not a measurement of your PC.</li>
<li>Muting the loudspeakers changes the Windows volume of the default output device; if the program is ended by force while you dictate, switch the sound on again in Windows.</li>
<li>Device failures can leave gaps in the audio. Models running at the same time compete for CPU and RAM.</li>
<li>Tested on Windows 11 x64. Other Windows versions, other graphics cards and a longer practical test with a real meeting for this version were not checked.</li></ul></section>

<footer>{display} · Europe/Berlin · Offline document without external fonts or scripts. The pictures and diagrams are real captures of this build's interface with sample text.</footer></main></body></html>'''

    page_html=english_headings(page())
    (out/'index.html').write_text(page_html,encoding='utf-8')
    parser=ManualTree();parser.feed(page_html);content={'build':meta['display'],'language':'en','body':parser.body()}
    (out/'manual.json').write_text(json.dumps(content,ensure_ascii=False),encoding='utf-8')
    embedded=root/'Source/src/assets/manual';embedded.mkdir(parents=True,exist_ok=True)
    # 0.15.0.1: the German manual again (user request 2026-12-12), from manual-de.py beside this script, with the pictures *-de.png
    german={'LOGO':LOGO};exec(compile((Path(__file__).parent/'manual-de.py').read_text(encoding='utf-8'),'manual-de.py','exec'),german)
    lang[0]='de';page_de=german['page_de'](fig,group,display,CSS);lang[0]='en'
    (out/'index-de.html').write_text(page_de,encoding='utf-8')
    parser=ManualTree();parser.feed(page_de);(out/'manual-de.json').write_text(json.dumps({'build':meta['display'],'language':'de','body':parser.body()},ensure_ascii=False),encoding='utf-8')
    for file in ['index.html','manual.json','index-de.html','manual-de.json']:shutil.copy2(out/file,embedded/file)
    shutil.copytree(out/'images',embedded/'images',dirs_exist_ok=True)
    print(json.dumps({'manual':'Portable/Manual/index.html','release':meta['display']}))
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--workspace',required=True);p.add_argument('--final',action='store_true');a=p.parse_args();create(a.workspace,a.final)
