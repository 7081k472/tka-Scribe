"""Generate the self-contained manual (offline HTML + native manual.json) in English and German from the frozen release identity and real WPF captures.

Texts: manual-en.py and manual-de.py beside this script (same pages, ids and pictures in the same order). This file adds the frame: the left
column with search and contents, back/next, styles. The app shows the same pages in its own window (src/ManualWindow.cs, manual.json).
Since 0.15.6.3 (user request 2026-12-31) the manual has one page per topic in six groups instead of 21 chapters on one long page.

Markup of a page: <article class="page" id data-group data-nav> with h1, p.lead, p.jump (links to the sections), h2 with id, p, ul, ol, ol.steps
(li begins with <strong>title</strong>), tables with two or three columns, details > summary + div (rare cases), div.box (tip) and div.box.warn,
div.two (text beside a picture), div.tasks (the task cards), ul.links, div.shot + ol.legend (picture with numbers), kbd, code, b, em, a.
[[fig name | caption]], [[wide name | caption]] (flow diagrams, full width) and [[img name | alt text]] insert pictures.
Anything new needs support in ManualWindow.cs as well."""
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

# Colours are the tka tokens, scheme A · Orange/Blue (classic-light / classic-dark), the default of the app; the page follows the Windows
# light/dark setting and shows its logo, src/assets/tka-Scribe-classic.svg.
LOGO='<svg viewBox="0 0 256 256" width="26" height="26" aria-hidden="true"><g fill="#026FA9"><rect y="68" width="40" height="120" rx="6"/><rect x="54" y="12" width="40" height="232" rx="6"/><rect x="108" y="48" width="40" height="160" rx="6"/><rect x="162" width="40" height="256" rx="6"/><rect x="216" y="80" width="40" height="96" rx="6"/></g><rect x="216" y="26" width="40" height="40" rx="6" fill="#D9530F"/></svg>'
ICON='<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">{}</svg>'
ICONS={'recording':'<rect x="9" y="3" width="6" height="11" rx="3"/><path d="M5 11a7 7 0 0 0 14 0M12 18v3"/>','dictation':'<rect x="3" y="6" width="18" height="12" rx="2"/><path d="M7 10h.01M11 10h.01M15 10h.01M8 14h8"/>','transcribe':'<path d="M14 3H6v18h12V7zM14 3v4h4M9 13v4M12 11v6M15 13v4"/>','files':'<circle cx="11" cy="11" r="6.5"/><path d="m16 16 5 5"/>'}
CSS='''
:root{color-scheme:light dark;--base:#F5F5F5;--card:#FFFFFF;--elevated:#EBEBEB;--ink:#141414;--muted:#595959;--border:#D4D4D4;--line:#E0E0E0;--accent:#026FA9;--accent-muted:#E0F2FE;--accent-text:#025E90;--amber-muted:#FFEDD5;--amber-text:#9A3412}
@media(prefers-color-scheme:dark){:root{--base:#121212;--card:#1A1A1A;--elevated:#242424;--ink:#F0F0F0;--muted:#A0A0A0;--border:#333333;--line:#2E2E2E;--accent-muted:#0D2538;--accent-text:#55B5E7;--amber-muted:#2E160B;--amber-text:#F0AC82}}
*{box-sizing:border-box}
body{margin:0;background:var(--base);color:var(--ink);font:16px/1.6 "Segoe UI Variable Text","Segoe UI",sans-serif}
a{color:var(--accent-text)}
:focus-visible{outline:2px solid var(--accent);outline-offset:2px}
.shell{display:grid;grid-template-columns:272px minmax(0,1fr);min-height:100vh}
/* left column */
.side{position:sticky;top:0;height:100vh;display:flex;flex-direction:column;padding:16px 0 12px;border-right:1px solid var(--line)}
.brand{display:flex;align-items:center;gap:10px;padding:0 16px 12px;font-weight:600;color:var(--ink);text-decoration:none}
.search{margin:0 16px 8px;position:relative}
.search input{width:100%;height:36px;padding:0 10px;font:inherit;font-size:15px;color:var(--ink);background:var(--card);border:1px solid var(--muted);border-radius:6px}
.search input::placeholder{color:var(--muted);opacity:1}
.scroll{overflow-y:auto;flex:1;padding:0 16px 8px}
.scroll h2{font-size:13px;font-weight:600;color:var(--muted);margin:10px 0 1px;line-height:20px}
.scroll ul{list-style:none;margin:0;padding:0}
.scroll li a{display:flex;justify-content:space-between;align-items:center;gap:8px;min-height:27px;padding:2px 10px;margin-left:8px;border-radius:6px;color:var(--ink);text-decoration:none;font-size:15px;line-height:22px}
.scroll li a:hover{background:var(--elevated)}
.scroll li a[aria-current]{background:var(--accent-muted);color:var(--accent-text);font-weight:600}
.scroll small{font-size:12px;font-weight:400;color:var(--muted)}
.hits a{flex-direction:column;align-items:flex-start!important;gap:0!important;margin-left:0!important}
.hits p{margin:10px;color:var(--muted);font-size:14px}
footer{max-width:960px;margin:14px auto 0;font-size:12px;color:var(--muted)}
.foot{padding:8px 16px 0;border-top:1px solid var(--line);font-size:12px;color:var(--muted);line-height:18px}
.menu{display:none}
/* page */
main{padding:20px 24px 40px;min-width:0}
.page{background:var(--card);border:1px solid var(--border);border-radius:8px;padding:32px 40px 24px;max-width:960px;margin:0 auto;scroll-margin-top:24px}
.js .page{display:none}.js .page.on{display:block}
.where{font-size:13px;color:var(--muted);margin:0 0 4px}
h1{font-size:30px;line-height:1.2;letter-spacing:-.01em;margin:0 0 8px;text-wrap:balance}h1:focus{outline:none}
.lead{font-size:18px;line-height:1.5;color:var(--muted);margin:0 0 20px;max-width:62ch}
.page h2{font-size:20px;line-height:1.3;margin:36px 0 8px;scroll-margin-top:20px}
.page h3{font-size:16px;margin:20px 0 4px}
.page p,.page li{max-width:68ch}.page li{margin:6px 0}
.jump{display:flex;flex-wrap:wrap;gap:4px 18px;margin:0 0 8px;padding:10px 0;border-top:1px solid var(--line);border-bottom:1px solid var(--line);font-size:14px}
.jump span{color:var(--muted)}
kbd{font:600 13px/1 "Segoe UI",sans-serif;border:1px solid var(--border);border-bottom-width:2px;border-radius:4px;padding:3px 6px;background:var(--elevated);white-space:nowrap}
code{font-size:14px;background:var(--elevated);padding:1px 5px;border-radius:4px;overflow-wrap:anywhere}
ol.steps{list-style:none;counter-reset:s;padding:0;margin:12px 0}
ol.steps>li{counter-increment:s;position:relative;padding:2px 0 14px 46px;margin:0}
ol.steps>li::before{content:counter(s);position:absolute;left:0;top:0;width:30px;height:30px;border-radius:50%;background:var(--accent);color:#fff;font-weight:700;font-size:14px;display:grid;place-items:center}
ol.steps>li:not(:last-child)::after{content:"";position:absolute;left:14px;top:34px;bottom:2px;width:2px;background:var(--line)}
ol.steps strong{display:block}
.box{border-radius:8px;padding:12px 16px;margin:16px 0;background:var(--accent-muted)}.box b{color:var(--accent-text)}
.box.warn{background:var(--amber-muted)}.box.warn b{color:var(--amber-text)}
.box p{margin:0}
details{border-bottom:1px solid var(--line)}details:first-of-type{border-top:1px solid var(--line)}
summary{cursor:pointer;padding:10px 4px 10px 28px;font-weight:600;list-style:none;position:relative;border-radius:4px}
summary::-webkit-details-marker{display:none}
summary::before{content:"";position:absolute;left:8px;top:18px;width:7px;height:7px;border-right:2px solid var(--muted);border-bottom:2px solid var(--muted);transform:rotate(-45deg)}
details[open]>summary::before{transform:rotate(45deg);top:15px}
summary:hover{background:var(--elevated)}
details>div{padding:0 4px 12px 28px}details>div>:first-child{margin-top:0}
figure{margin:16px 0}figure a{display:block;width:fit-content;max-width:100%}figure img{display:block;max-width:100%;height:auto;border:1px solid var(--border);border-radius:8px;background:#fff}
figcaption{font-size:13px;color:var(--muted);margin-top:6px}
.two{display:grid;grid-template-columns:minmax(0,1fr) minmax(0,340px);gap:32px;align-items:start}
.pair{grid-template-columns:repeat(2,minmax(0,1fr))}
.scroller{overflow-x:auto}
table{border-collapse:collapse;width:100%;font-size:15px;margin:8px 0 12px}th,td{text-align:left;vertical-align:top;padding:9px 12px 9px 0;border-bottom:1px solid var(--line)}th{font-size:13px;color:var(--muted);font-weight:600}
/* tasks on the start page */
.tasks{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:12px;margin:8px 0}
.tasks a{display:grid;grid-template-columns:28px 1fr;gap:2px 12px;padding:16px;border:1px solid var(--border);border-radius:8px;color:var(--ink);text-decoration:none}
.tasks a:hover{border-color:var(--accent);background:var(--accent-muted)}
.tasks svg{width:26px;height:26px;color:var(--accent-text);grid-row:span 2}
.tasks strong{font-size:17px;line-height:26px}.tasks span{color:var(--muted);font-size:15px;line-height:1.45}
.links{columns:2;column-gap:32px;list-style:none;padding:0;margin:4px 0}.links li{margin:0 0 8px;break-inside:avoid}
/* numbered picture */
.shot{position:relative;margin:16px 0;width:fit-content;max-width:100%}.shot img{display:block;max-width:100%;height:auto;border:1px solid var(--border);border-radius:8px}
.pin,.legend li::before{display:grid;place-items:center;width:26px;height:26px;border-radius:50%;background:#141414;color:#fff;font:700 13px/1 "Segoe UI",sans-serif;border:2px solid #fff}
.pin{position:absolute;transform:translate(-50%,-50%);cursor:pointer;padding:0}
.pin.on{background:var(--accent)}
.legend{list-style:none;padding:0;margin:12px 0;display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:4px 24px}
.legend{counter-reset:n}.legend li{counter-increment:n;position:relative;padding:8px 8px 8px 46px;border-radius:6px;margin:0}.legend li.on{background:var(--accent-muted)}.legend li::before{content:counter(n);position:absolute;left:8px;top:9px}.legend li.on::before{background:var(--accent)}
.legend strong{display:block}
.pager{display:flex;justify-content:space-between;gap:16px;margin-top:36px;padding-top:14px;border-top:1px solid var(--line);font-size:15px}
.pager a{text-decoration:none}.pager a:hover{text-decoration:underline}.pager small{display:block;color:var(--muted);font-size:12px}.pager .next{text-align:right;margin-left:auto}
@media(max-width:960px){.shell{grid-template-columns:208px minmax(0,1fr)}.brand,.scroll{padding-left:10px;padding-right:10px}.search{margin:0 10px 8px}.scroll li a{margin-left:0}main{padding:12px 12px 32px}.page{padding:24px 24px 20px}.two,.legend{grid-template-columns:minmax(0,1fr)}.two figure img{max-width:min(100%,420px)}.pin{width:18px;height:18px;font-size:10px;border-width:1px}}
@media(max-width:620px){
 .shell{display:block}.side{position:static;height:auto;padding:10px 0 0;border:0;border-bottom:1px solid var(--line)}
 .brand{padding-bottom:10px}.menu{display:block;margin:0 16px 10px;height:36px;font:inherit;font-size:15px;font-weight:600;border:0;border-radius:6px;background:var(--elevated);color:var(--ink)}
 .js .side:not(.open) .scroll{display:none}.side.open .scroll{max-height:60vh}.foot{display:none}
 main{padding:12px}.page{padding:20px 16px}.two,.tasks,.legend{grid-template-columns:minmax(0,1fr)}.links{columns:1}h1{font-size:26px}
}
@media print{.side,.pager,.jump,footer{display:none}.shell{display:block}.js .page{display:block;border:0;break-after:page}details>div{display:block}}
@media(prefers-reduced-motion:no-preference){.scroll li a,.tasks a,.legend li{transition:background-color .12s}}
'''
JS='''
const $=(s,r=document)=>r.querySelector(s),$$=(s,r=document)=>[...r.querySelectorAll(s)];
const pages=$$('.page'),nav=$('#nav'),side=$('#side'),menu=$('#menu'),q=$('#q'),contents=[...nav.children],T=document.body.dataset;
const el=(t,p={},...c)=>{const e=Object.assign(document.createElement(t),p);e.append(...c);return e};
const narrow=()=>innerWidth<=620;
function open(o){side.classList.toggle('open',o);menu.setAttribute('aria-expanded',o);menu.textContent=o?T.hide:T.show}
// Search: every page, section and fold-out that contains all words; a match in the title of a page comes first.
const index=pages.flatMap(p=>{const name=$('h1',p).textContent,own=[p.dataset.nav,name,$('.lead',p).textContent].join(' ');
 return [{page:p,title:p.dataset.nav,sub:p.dataset.group,id:p.id,text:own.toLowerCase(),top:true},...$$('h2[id],details[id]',p).map(e=>{let text=e.textContent;
  if(e.matches('h2'))for(let n=e.nextElementSibling;n&&!n.matches('h2,.pager');n=n.nextElementSibling)if(!n.matches('details'))text+=' '+n.textContent;
  return {page:p,title:(e.matches('details')?$('summary',e):e).textContent,sub:p.dataset.nav,id:e.id,text:text.toLowerCase()}})]});
function search(){const words=q.value.toLowerCase().split(/\\s+/).filter(Boolean);if(!words.length)return nav.replaceChildren(...contents);
 const in_=(x,t)=>words.every(w=>t.toLowerCase().includes(w)),found=index.filter(x=>in_(x,x.text)).sort((a,b)=>(in_(b,b.title)-in_(a,a.title))||((b.top||0)-(a.top||0)));
 const ul=el('ul',{className:'hits'},...found.slice(0,14).map(x=>el('li',{},el('a',{href:'#'+x.id},x.title,el('small',{textContent:x.sub})))));
 if(!found.length)ul.append(el('li',{},el('p',{textContent:T.none})));nav.replaceChildren(el('h2',{textContent:T.hits}),ul)}
function show(focus){let t;try{t=document.getElementById(decodeURIComponent(location.hash.slice(1)))}catch{}const page=t?.closest('.page')||pages[0];
 pages.forEach(p=>p.classList.toggle('on',p===page));contents.flatMap(c=>$$('a',c)).forEach(a=>a.hash==='#'+page.id?a.setAttribute('aria-current','page'):a.removeAttribute('aria-current'));
 open(false);document.title=page.dataset.nav+' · tka-Scribe';
 if(t&&t!==page){if(t.matches('details'))t.open=true;t.scrollIntoView({block:'start'})}else scrollTo(0,0);
 if(focus)(t?.matches('details')?$('summary',t):$('h1',page)).focus({preventScroll:true})}
addEventListener('hashchange',()=>show(true));
q.addEventListener('input',()=>{search();if(narrow())open(!!q.value)});
q.addEventListener('keydown',e=>{if(e.key==='Escape'){q.value='';search()}if(e.key==='Enter')$('.hits a')?.click()});
menu.onclick=()=>open(!side.classList.contains('open'));
const mark=n=>$$('[data-n]').forEach(e=>e.classList.toggle('on',e.dataset.n===n));
$$('[data-n]').forEach(e=>['mouseenter','focus','click'].forEach(k=>e.addEventListener(k,()=>mark(e.dataset.n))));
addEventListener('beforeprint',()=>$$('details').forEach(d=>d.open=true));
show(false);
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
def english_headings(text):
    text=re.sub(r'(<h[12][^>]*>)([^<]*)(</h[12]>)',lambda m:m[1]+title_case(m[2])+m[3],text)
    return re.sub(r'(data-nav=")([^"]*)(")',lambda m:m[1]+title_case(m[2])+m[3],text)
def texts(name):
    found={};exec(compile((Path(__file__).parent/name).read_text(encoding='utf-8'),name,'exec'),found);return found['TEXT'],found['PAGES']
ARTICLE=re.compile(r'<article class="page" id="([a-z-]+)" data-group="([^"]+)" data-nav="([^"]+)">(.*?)</article>',re.S)
def check_pair(en,de):
    """Both languages have the same pages, ids, links, pictures and fold-outs in the same order."""
    for what,pattern in (('ids',r'\sid="([^"]+)"'),('links',r'href="#([^"]+)"'),('pictures',r'\[\[(\w+ [\w.-]+)'),('fold-outs','<(details)'),('tables','<(t[rhd])>'),('steps',r'<(ol|li|ul)\b')):
        a,b=re.findall(pattern,en),re.findall(pattern,de)
        if a!=b:raise SystemExit(f'Manual: the {what} differ between English and German: '+str(next(((x,y) for x,y in zip(a,b) if x!=y),(len(a),len(b)))))
def create(root,final=False):
    root=Path(root);meta=json.loads((root/'Source/release/release.json').read_text(encoding='utf-8-sig'));out=root/'Portable/Manual';migrate(root,out);out.mkdir(parents=True,exist_ok=True)
    display=html.escape(meta['display'])
    def optional(name):return (out/'images'/name).exists()
    # Screenshots are captured at 192 DPI (2x) and shown in their original size, never enlarged.
    def size(name):
        data=(out/'images'/name).read_bytes();w,h=struct.unpack('>II',data[16:24]);at=data.find(b'pHYs')
        ppm=struct.unpack('>I',data[at+4:at+8])[0] if at>0 else 3780
        # the first run of a release still sees the pictures of the previous one; only the run after the capture is strict
        if final and abs(ppm-7559)>5:raise SystemExit(f'Manual image {name} is not captured at 192 DPI (2x)')
        return f'width="{round(w*3780/ppm)}" height="{round(h*3780/ppm)}" '
    def build(language,text,source):
        def picture(m):
            kind,name,caption=m[1],m[2],m[3].strip()
            # German pages use name-de.png when it was captured, otherwise the English picture
            if language=='de' and optional(name[:-4]+'-de.png'):name=name[:-4]+'-de.png'
            if not optional(name):
                if final:raise SystemExit('Manual image missing: '+name)
                return ''
            wide=' wide' if kind=='wide' else '';image=f'<img class="picture{wide}" {size(name)}src="images/{name}" alt="{html.escape(caption)}">'
            return image if kind=='img' else f'<figure><a href="images/{name}">{image}</a><figcaption>{caption}</figcaption></figure>'
        source=re.sub(r'\[\[(fig|wide|img) ([\w.-]+) \| ([^\]]+)\]\]',picture,source)
        if language=='en':source=english_headings(source)
        pages=[]
        for id_,group,label,body in ARTICLE.findall(source):
            count=iter(range(1,99));body=re.sub(r'<details>',lambda m:f'<details id="{id_}-d{next(count)}">',body)
            pages.append((id_,group,label,body))
        content='<body>'+''.join(f'<article class="page" id="{i}" data-group="{g}" data-nav="{n}">{b}</article>' for i,g,n,b in pages)+'</body>'
        parser=ManualTree();parser.feed(content);tree={'build':meta['display'],'language':language,'body':parser.root['children'][0]}
        groups=list(dict.fromkeys(g for _,g,_,_ in pages))
        nav=''.join(f'<h2>{g}</h2><ul>'+''.join(f'<li><a href="#{i}">{n}</a></li>' for i,h,n,_ in pages if h==g)+'</ul>' for g in groups)
        shown=[]
        for at,(id_,group,label,body) in enumerate(pages):
            step=lambda other,cls,word:f'<a class="{cls}" href="#{other[0]}"><small>{word}</small>{other[2]}</a>'
            pager='<div class="pager">'+(step(pages[at-1],'prev',text['back']) if at else '')+(step(pages[at+1],'next',text['next']) if at+1<len(pages) else '')+'</div>'
            body=body.replace('<h1>',f'<p class="where">{group}</p><h1 tabindex="-1">',1)
            body=re.sub(r'<table>.*?</table>',lambda m:'<div class="scroller">'+m[0]+'</div>',body,flags=re.S)
            body=re.sub(r'(<div class="tasks">)(.*?)(</div>)',lambda m:m[1]+re.sub(r'(<a href="#([a-z]+)">)',lambda a:a[1]+ICON.format(ICONS[a[2]]),m[2])+m[3],body,flags=re.S)
            shown.append(f'<article class="page" id="{id_}" data-group="{group}" data-nav="{label}">{body}{pager}</article>')
        attributes=' '.join(f'data-{k}="{html.escape(text[k])}"' for k in ('hits','none','show','hide'))
        document=(f'<!doctype html><html lang="{language}"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>tka-Scribe · {text["title"]}</title><style>{CSS}</style></head>'
            f'<body {attributes}><script>document.documentElement.classList.add("js")</script><div class="shell"><div class="side" id="side"><a class="brand" href="#overview">{LOGO}{text["title"]}</a>'
            f'<div class="search"><input id="q" type="search" placeholder="{text["search"]}" aria-label="{text["search"]}" autocomplete="off"></div>'
            f'<button class="menu" id="menu" aria-expanded="false" aria-controls="nav">{text["show"]}</button><nav class="scroll" id="nav" aria-label="{text["contents"]}">{nav}</nav><div class="foot">tka-Scribe {display}</div></div>'
            f'<main>{"".join(shown)}<footer>{text["foot"]}</footer></main></div><script>{JS}</script></body></html>')
        return document,tree
    embedded=root/'Source/src/assets/manual';embedded.mkdir(parents=True,exist_ok=True)
    (text_en,pages_en),(text_de,pages_de)=texts('manual-en.py'),texts('manual-de.py');check_pair(pages_en,pages_de)
    for language,text,source,page,data in (('en',text_en,pages_en,'index.html','manual.json'),('de',text_de,pages_de,'index-de.html','manual-de.json')):
        document,tree=build(language,text,source)
        (out/page).write_text(document,encoding='utf-8');(out/data).write_text(json.dumps(tree,ensure_ascii=False),encoding='utf-8')
        for file in (page,data):shutil.copy2(out/file,embedded/file)
    shutil.copytree(out/'images',embedded/'images',dirs_exist_ok=True)
    print(json.dumps({'manual':'Portable/Manual/index.html','release':meta['display']}))
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--workspace',required=True);p.add_argument('--final',action='store_true');a=p.parse_args();create(a.workspace,a.final)
