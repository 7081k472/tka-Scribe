"""German pages of the manual (since 0.15.6.3 one page per topic). make-manual.py reads TEXT and PAGES of this file and of manual-en.py.
Both files have the same pages, ids and pictures in the same order: every change here needs the same change there.
Markup: see the head of make-manual.py. [[fig name | caption]] and [[wide name | caption]] insert a picture (name-de.png when there is one)."""

TEXT = dict(lang='de', title='Anleitung', search='Anleitung durchsuchen', contents='Inhalt', show='Inhalt anzeigen', hide='Inhalt ausblenden',
            hits='Treffer', none='Nichts gefunden. Versuchen Sie ein anderes Wort.', back='Zurück', next='Weiter',
            foot='Offline-Dokument ohne externe Schriften oder Skripte. Alle Bilder zeigen diese Version mit Beispieltext.')

PAGES = r'''
<article class="page" id="overview" data-group="Erste Schritte" data-nav="Übersicht">
<h1>Was möchten Sie tun?</h1>
<p class="lead">tka-Scribe schreibt Besprechungen mit, fasst sie zusammen und nimmt Diktate in jedem Programm auf. Alles läuft auf Ihrem Computer.</p>
<div class="tasks">
<a href="#recording"><strong>Besprechung aufnehmen</strong><span>Mitschreiben lassen, zusammenfassen, übersetzen</span></a>
<a href="#dictation"><strong>Überall diktieren</strong><span>Tastenkürzel drücken, sprechen, Text erscheint am Cursor</span></a>
<a href="#transcribe"><strong>Datei transkribieren</strong><span>Vorhandene Aufnahme oder Video in Text verwandeln</span></a>
<a href="#files"><strong>Etwas wiederfinden</strong><span>Alle Besprechungen durchsuchen, Ordner und Dateien</span></a>
</div>
<p>Zum ersten Mal hier? Der <a href="#start">Schnellstart</a> führt in vier Schritten zur ersten Aufnahme.</p>
<h2 id="overview-often">Häufig gesucht</h2>
<ul class="links">
<li><a href="#faq-no-text">Es erscheint kein Text</a></li>
<li><a href="#faq-audio">Computer-Audio fehlt</a></li>
<li><a href="#recording-new">Neue Besprechung beginnen</a></li>
<li><a href="#faq-english">Alles ist auf Englisch</a></li>
<li><a href="#faq-gone">Die App ist verschwunden</a></li>
<li><a href="#shortcuts">Alle Tastenkürzel</a></li>
<li><a href="#models">Welches Modell ist das richtige?</a></li>
<li><a href="#files-folders">Wo sind meine Dateien?</a></li>
</ul>
<h2 id="overview-flow">So hängt alles zusammen</h2>
[[wide diagram-meeting.png | Vom Ton zum Text. Zusammenfassung und Übersetzung sind optional.]]
</article>

<article class="page" id="start" data-group="Erste Schritte" data-nav="Schnellstart">
<h1>In vier Schritten zur ersten Aufnahme</h1>
<p class="lead">Die App muss nicht installiert werden. Ein Ordner, in den Sie schreiben dürfen, genügt.</p>
<div class="two"><div>
<ol class="steps">
<li><strong>Entpacken</strong>Entpacken Sie das ZIP vollständig, zum Beispiel nach <code>C:\Tools\tka-Scribe</code>.</li>
<li><strong>Starten</strong>Öffnen Sie <code>tka-Scribe.exe</code> im Ordner <code>Portable</code>. Fehlen die Modelle, bietet die App den Download an.</li>
<li><strong>Quellen prüfen</strong><b>Mikrofon</b> nimmt Ihre Stimme auf, <b>Computer-Audio</b> alle, die Sie über den Computer hören. Beide sind angehakt.</li>
<li><strong>Aufnahme starten</strong>Sprechen Sie einen Satz. Er erscheint nach kurzer Zeit im Transkript. <b>Stopp</b> beendet und speichert.</li>
</ol></div>
[[fig main-simple-light.png | So sieht die App nach dem ersten Start aus.]]</div>
<div class="box"><p><b>Der erste Start dauert länger.</b> Die App lädt die Modelle und misst einmal, ob Prozessor oder Grafikkarte schneller ist. Das kann einige Minuten dauern.</p></div>
<h2 id="start-more">Mehr dazu</h2>
<details><summary>Lieber installieren statt entpacken?</summary><div><p>Auf GitHub gibt es einen Installer. Er richtet die App unter <code>C:\Programme\tka-Scribe</code> ein; Windows fragt dafür einmal nach Administratorrechten. Einstellungen und Aufnahmen liegen dann unter <code>%LOCALAPPDATA%\tka-Scribe</code>.</p></div></details>
<details><summary>Was wird beim ersten Start heruntergeladen?</summary><div><p>Die Downloads von GitHub enthalten nur das Programm. Die App fragt, ob Sie Parakeet Ultra oder das sehr kleine TinyASR zum Mitschreiben möchten, und lädt die Modelle einmalig nach. Mit den Standardmodellen sind das 4,5 GB. Sie können die App währenddessen benutzen.</p>
[[fig model-setup.png | Die Auswahl beim ersten Start.]]</div></details>
<details><summary>Welcher Computer wird gebraucht?</summary><div><p>Windows 11 (x64) und mehrere GB freier Speicherplatz für die Modelle. Eine Grafikkarte ist nicht nötig, macht aber vieles schneller.</p></div></details>
<details><summary>Sprache der Oberfläche ändern</summary><div><p>Auf einem deutschen Windows startet eine neue Kopie auf Deutsch, sonst auf Englisch. Umschalten: <b>Einstellungen › Allgemein › Programmsprache</b>.</p></div></details>
</article>

<article class="page" id="window" data-group="Erste Schritte" data-nav="Das Fenster">
<h1>Das Fenster auf einen Blick</h1>
<p class="lead">Zeigen Sie auf eine Nummer im Bild oder in der Liste, um den passenden Bereich zu finden.</p>
<div class="shot">[[img main-light.png | Das Hauptfenster in der erweiterten Ansicht mit nummerierten Bereichen]]
<button class="pin" data-n="1" style="left:62.5%;top:4.3%">1</button><button class="pin" data-n="2" style="left:85.2%;top:9%">2</button><button class="pin" data-n="3" style="left:32%;top:14%">3</button><button class="pin" data-n="4" style="left:32%;top:25.8%">4</button><button class="pin" data-n="5" style="left:67.4%;top:29.6%">5</button><button class="pin" data-n="6" style="left:.8%;top:25.8%">6</button><button class="pin" data-n="7" style="left:32%;top:69.9%">7</button><button class="pin" data-n="8" style="left:.8%;top:86.8%">8</button></div>
<ol class="legend">
<li data-n="1"><strong>Kopfbereich</strong> Ansicht umschalten, Ordner, Suche, Dateien, Einstellungen, Beenden. Das Logo links öffnet diese Anleitung</li>
<li data-n="2"><strong>Aufnahme</strong> Starten, Pause, Stopp. Links daneben Bildschirme und Themenzusatz</li>
<li data-n="3"><strong>Quellen</strong> Mikrofon und Computer-Audio mit Gerät und Pegel</li>
<li data-n="4"><strong>Transkript</strong> Jeder Absatz mit Zeit, Quelle und Sprecher</li>
<li data-n="5"><strong>Werkzeuge</strong> Übersetzung, Schriftgröße, Kopieren, Ordner, Sprecher, Clear All</li>
<li data-n="6"><strong>Zusammenfassung</strong> Laufende Zusammenfassung, darüber ihre Optionen</li>
<li data-n="7"><strong>Zusätzliche Informationen</strong> Notizen und Screenshots zum Transkript</li>
<li data-n="8"><strong>Modelle und Status</strong> Verwendete Modelle, Auslastung, Version</li>
</ol>
<h2 id="views">Einfach oder Erweitert?</h2>
<p>Umgeschaltet wird oben rechts. Dabei ändert sich nur, was Sie sehen; Laufendes läuft weiter.</p>
<table><tr><th>Ansicht</th><th>Dafür gedacht</th></tr>
<tr><td><b>Einfach</b></td><td>Aufnehmen, mitlesen und übersetzen. Mehr ist nicht zu sehen.</td></tr>
<tr><td><b>Erweitert</b></td><td>Zusätzlich Zusammenfassung, Bildschirme, Thema, Suche, Dateien und Namen der Sprecher.</td></tr></table>
<h2 id="window-more">Mehr dazu</h2>
<details><summary>Was bedeuten die Punkte an den Modellen?</summary><div><p>Hauptfarbe (Blau im Schema A): installiert, noch nicht geladen. Orange: geladen und bereit. Grau: nicht installiert.</p></div></details>
<details><summary>Schließen, ausblenden, beenden</summary><div><p><b>X</b> blendet die App in den Infobereich aus, eine Aufnahme läuft weiter. Ein Doppelklick auf das Symbol holt sie zurück.</p><p>Die Ein/Aus-Schaltfläche oben rechts beendet die App, sobald offene Dateien gespeichert sind. <b>Abbrechen &amp; beenden</b> wartet nicht; Unfertiges kann dabei verloren gehen.</p></div></details>
<details><summary>Bedienung über Infobereich und Taskleiste</summary><div><p>Ein Rechtsklick auf das Symbol startet, pausiert und beendet Aufnahmen, auf Wunsch gleich mit Bildschirmen und Zusammenfassung. Die App fragt vorher nach dem Thema: Enter fährt fort, Esc bricht ab. Ein kleiner Punkt am Symbol zeigt eine laufende Aufnahme.</p></div></details>
<details><summary>Transkript und Zusammenfassung verschieben und vergrößern</summary><div><ul><li>Ziehen Sie die Linie zwischen beiden Spalten; ein Doppelklick setzt sie zurück.</li><li><b>A−</b> und <b>A+</b> ändern die Schriftgröße.</li><li>Wer hochscrollt, kommt mit <b>Zum neuesten Eintrag</b> zurück ans Ende.</li></ul></div></details>
<details><summary>Auslastung und lange Modellnamen</summary><div><p>In der erweiterten Ansicht stehen unten rechts CPU, GPU, SSD und RAM; ein Klick öffnet den Task-Manager. Zeigen Sie auf einen gekürzten Modellnamen, um ihn ganz zu lesen.</p></div></details>
</article>

<article class="page" id="recording" data-group="Besprechungen" data-nav="Aufnehmen">
<h1>Eine Besprechung aufnehmen</h1>
<p class="lead">Starten, laufen lassen, danach lesen. Sie müssen nicht mitschreiben.</p>
<ol class="steps">
<li><strong>Thema eingeben</strong>Zum Beispiel „Quartalsplanung“. Es steht später in allen Dateinamen. Das Feld gibt es in der erweiterten Ansicht. Lassen Sie es leer, bietet die App es nach dem Stopp noch einmal an.</li>
<li><strong>Aufnahme starten</strong>Das Transkript wächst Absatz für Absatz.</li>
<li><strong>Mitlesen</strong>Öffnen Sie bei Bedarf die <a href="#summary">Zusammenfassung</a> oder die <a href="#translation">Übersetzung</a>. Beides geht auch mitten in der Aufnahme.</li>
<li><strong>Stopp</strong>Die App schreibt die letzten Absätze fertig und speichert alles in einem Ordner.</li>
</ol>
<div class="box warn"><p><b>Sagen Sie den anderen, dass Sie aufnehmen.</b> Die App informiert niemanden für Sie.</p></div>
<h2 id="recording-new">Neue Besprechung beginnen</h2>
<p><b>Clear All</b> über dem Transkript beginnt von vorn. Eine laufende Aufnahme wird vorher beendet und gespeichert. Gespeicherte Aufnahmen bleiben erhalten.</p>
<h2 id="recording-call">Bei Anrufen erinnern lassen</h2>
<p>Beginnt in Teams, Zoom, Webex, Slack, Skype oder GoTo Meeting ein Anruf, bietet die App unten rechts eine Aufnahme an, und am Ende das Beenden. Von selbst startet nichts. Anrufe im Webbrowser erkennt sie nicht.</p>
<h2 id="accuracy">Schnell, Ausgewogen oder Genau</h2>
<p>Mit den Parakeet-Modellen wählen Sie das über dem Transkript (erweiterte Ansicht). <b>Genau</b> prüft jeden fertigen Absatz noch einmal; sein Text kann sich deshalb nach einigen Sekunden ändern. Die Wahl gilt ab der nächsten Aufnahme.</p>
<h2 id="recording-more">Mehr dazu</h2>
<details><summary>Was passiert, wenn der PC schläft oder gesperrt wird?</summary><div><p>Sperren stört nicht. Während einer Aufnahme geht der PC auch nicht von selbst in den Ruhezustand. Klappen Sie ihn zu, pausiert die Aufnahme und läuft nach dem Aufwachen weiter. Das Transkript vermerkt die Lücke.</p></div></details>
<details><summary>Lange Aufnahmen</summary><div><p>Alle 30 Minuten beginnt ein neuer Dateiteil. Ton und Text laufen dabei ohne Unterbrechung weiter. Die Länge ändern Sie unter <b>Einstellungen › Aufnahme</b>.</p></div></details>
<details><summary>Was passiert bei einem Fehler?</summary><div><ul><li>Fällt die Erkennung aus, läuft die Tonaufnahme weiter, und die App startet die Erkennung neu. Nach drei Versuchen nimmt sie nur noch den Ton auf.</li><li>Stürzt die App ab, startet sie neu, speichert das Bisherige und nimmt in einem neuen Ordner weiter auf.</li><li>Bei weniger als 1 GB freiem Speicherplatz erscheint ein Hinweis.</li></ul><p>Fehlenden Text können Sie später aus der MP3 erzeugen: <a href="#transcribe">Dateien transkribieren</a>.</p></div></details>
<details><summary>Lautsprecher werden doppelt mitgeschrieben</summary><div><p>Lassen Sie <b>Lautsprecherecho aus dem Mikrofon entfernen</b> eingeschaltet (Einstellungen › Aufnahme). Es braucht einige Sekunden, bis es wirkt. Mit Kopfhörern tritt das Problem nicht auf.</p></div></details>
<details><summary>Leise und laute Stimmen</summary><div><p>Die <b>Pegelanpassung</b> hebt leise Stimmen für die Erkennung an und senkt laute. Die gespeicherte MP3 bleibt unverändert.</p></div></details>
</article>

<article class="page" id="summary" data-group="Besprechungen" data-nav="Zusammenfassen">
<h1>Die Besprechung zusammenfassen lassen</h1>
<p class="lead">Ein lokales Modell hält fest, was besprochen und entschieden wurde, schon während Sie noch reden.</p>
<div class="two"><div>
<ol class="steps">
<li><strong>Zusammenfassung öffnen</strong>Klicken Sie in der erweiterten Ansicht auf <b>Zusammenfassung</b>. Links öffnet sich die Spalte.</li>
<li><strong>Automatik einschalten</strong>Mit <b>Auto</b> kommt alle paar Minuten ein Abschnitt dazu. Den Abstand stellen Sie daneben ein (0,5 bis 30 Minuten).</li>
<li><strong>Oder auf Knopfdruck</strong><b>Alles neu erstellen</b> fasst das ganze Transkript zusammen, auch nach <b>Stopp</b>. Es ersetzt die bisherigen Abschnitte.</li>
</ol></div>
[[fig summary-menu-light.png | Die Zusammenfassungsspalte mit der Auswahl des Modells.]]</div>
<h2 id="summary-language">Sprache wählen</h2>
<p><b>Auto</b> nimmt die Sprache, in der überwiegend gesprochen wurde. Soll es immer dieselbe sein, wählen Sie sie in der Liste.</p>
<h2 id="summary-own">Mit eigenen Worten steuern</h2>
<p>Unter <b>Einstellungen › Besprechungszusammenfassung</b> schreiben Sie, worauf es Ihnen ankommt. Zum Beispiel:</p>
<ul><li>„Nur Stichpunkte, höchstens zehn.“</li><li>„Nur Entscheidungen und offene Fragen, mit den Namen der Zuständigen.“</li></ul>
<div class="box warn"><p><b>Prüfen Sie wichtige Aussagen.</b> Zusammenfassungen sind KI-Text und können Fakten falsch wiedergeben.</p></div>
<h2 id="summary-more">Mehr dazu</h2>
<details><summary>Welches Modell, und wie schnell ist es?</summary><div><p>Enthalten ist das schnelle Qwen3.5 2B, empfohlen das genauere Qwen3.5 9B. Alle Stufen stehen unter <a href="#models-summary">Modelle wählen</a>, Messwerte unter <a href="#technical-measured">Technik</a>.</p></div></details>
<details><summary>Laufende Zusammenfassung stoppen</summary><div><p><b>Abbrechen</b> hält sie an. Fertige Abschnitte bleiben.</p></div></details>
<details><summary>Gesamtzusammenfassung nach Stopp</summary><div><p>Unter <b>Einstellungen › Besprechungszusammenfassung</b> legen Sie fest, ob nach jeder Aufnahme von selbst eine Zusammenfassung über alles geschrieben wird.</p></div></details>
</article>

<article class="page" id="translation" data-group="Besprechungen" data-nav="Übersetzen">
<h1>In eine zweite Sprache übersetzen</h1>
<p class="lead">Neben dem Transkript erscheint jeder fertige Absatz in der Sprache Ihrer Wahl.</p>
<div class="two"><div>
<ol class="steps">
<li><strong>Übersetzungssymbol anklicken</strong>Es ist das Schriftzeichen mit dem A über dem Transkript. Rechts öffnet sich eine zweite Spalte.</li>
<li><strong>Sprache wählen</strong>Die Liste steht direkt daneben, mit zwölf Sprachen. Ein Wechsel übersetzt alles noch einmal.</li>
</ol>
<p>Ein weiterer Klick auf das Symbol schließt die Spalte.</p></div>
[[fig main-simple-translation.png | Links das Original, rechts die Übersetzung.]]</div>
<h2 id="translation-better">Genauer übersetzen</h2>
<p>Enthalten ist TranslateGemma 4B. Das größere <b>TranslateGemma 12B</b> übersetzt genauer, aber langsamer (7,3 GB Download, etwa 9 GB Arbeitsspeicher). Klicken Sie unten auf <b>Übersetzung</b>, um es zu laden und zu verwenden.</p>
<h2 id="translation-more">Mehr dazu</h2>
<details><summary>Die Übersetzung kommt spät</summary><div><p>Übersetzt wird erst, wenn ein Absatz fertig ist, und das Mitschreiben hat immer Vorrang. Die Balken unter dem Text zeigen, was noch wartet: links Ton, rechts Absätze zum Übersetzen. <b>Stopp</b> übersetzt vor dem Speichern alles Wartende.</p></div></details>
<details><summary>Ein Absatz wird nicht übersetzt</summary><div><p>Er ist vermutlich schon in der gewählten Sprache. Dann bleibt er, wie er ist.</p></div></details>
<details><summary>Wo wird die Übersetzung gespeichert?</summary><div><p>In einer eigenen Textdatei neben dem Transkript. Im Dateinamen steht die Sprache.</p></div></details>
</article>

<article class="page" id="speakers" data-group="Besprechungen" data-nav="Sprecher benennen">
<h1>Wer hat was gesagt?</h1>
<p class="lead">Die App unterscheidet Stimmen und merkt sich auf Wunsch die Namen.</p>
<ol class="steps">
<li><strong>Personensymbol anklicken</strong>Es steht über dem Transkript in der erweiterten Ansicht. Je Stimme sehen Sie ein Feld: Sprecher 1, Sprecher 2 und so weiter.</li>
<li><strong>Namen eintragen</strong>Er ersetzt die Nummer überall, auch in allem, was schon gesagt wurde.</li>
<li><strong>Beim nächsten Mal bestätigen</strong>Erkennt die App die Stimme wieder, steht der Name grau da. <b>✓</b> übernimmt ihn, <b>✕</b> verwirft ihn.</li>
</ol>
<div class="box warn"><p><b>Die Zuordnung ist eine Hilfe, kein Beweis.</b> Kurze Beiträge, Durcheinanderreden, ähnliche Stimmen und mehr als etwa sechs Personen werden oft falsch zugeordnet.</p></div>
<h2 id="speakers-same">Dieselbe Person klingt anders</h2>
<p>Über ein Headset klingt eine Stimme anders als im Raum. Wird jemand nicht erkannt, wählen Sie die Person mit <b>▾</b> neben dem Feld. Die App lernt den neuen Klang dazu.</p>
<p>Ist jemand schon doppelt gespeichert, öffnen Sie <b>Einstellungen › Sprecher</b> und klicken neben dem Profil auf <b>Zusammenführen mit …</b>. Das lässt sich nicht rückgängig machen.</p>
<h2 id="speakers-profiles">Stimmprofile ansehen und aufräumen</h2>
<p><b>Einstellungen › Sprecher</b> zeigt alle gespeicherten Personen. Unter <b>Details</b> hören Sie die Abschnitte, aus denen die Stimme gelernt wurde. <b>✕</b> entfernt einen, der nicht dazugehört.</p>
<h2 id="speakers-more">Mehr dazu</h2>
<details><summary>So läuft die Erkennung ab</summary><div>[[wide diagram-speakers.png | Vom Absatz zur gelernten Stimme. Ein Name gilt erst, wenn Sie ihn bestätigen.]]<p>Nach <b>Stopp</b> vergleicht die App alle Stimmen noch einmal mit dem Wissen der ganzen Besprechung und korrigiert die Zuordnung.</p></div></details>
<details><summary>Zwei Personen stehen in einem Absatz</summary><div><p>Mit den Parakeet-Modellen trennt die App einen Absatz, wenn die Stimme wechselt. Dafür braucht jede Stimme etwa drei Sekunden. Whisper und Nemotron behalten einen Sprecher je Absatz.</p></div></details>
<details><summary>Sprechererkennung ausschalten</summary><div><p><b>Einstellungen › Sprecher › Sprecher erkennen</b>.</p></div></details>
<details><summary>Was bedeuten die Skalen im Profil?</summary><div><p>Sie beschreiben die Stimme: Tonhöhe, Sprachmelodie, Klangfarbe, Tempo, Pausen und Klarheit. Ab drei Personen vergleicht eine Tabelle, wie ähnlich sich zwei Stimmen sind.</p></div></details>
</article>

<article class="page" id="screens" data-group="Besprechungen" data-nav="Bilder und Notizen">
<h1>Folien, Notizen und Screenshots dazunehmen</h1>
<p class="lead">Für alles, was gezeigt oder geschrieben, aber nicht gesprochen wird. Beides gibt es in der erweiterten Ansicht.</p>
<h2 id="screens-record">Den Bildschirm mitaufnehmen</h2>
<ol class="steps">
<li><strong>Auf ein Monitor-Symbol zeigen</strong>Auf dem zugehörigen Bildschirm erscheint seine Nummer. So wissen Sie, welcher es ist.</li>
<li><strong>Anklicken</strong>Das Symbol wird farbig, der Bildschirm wird mit aufgenommen. Ein zweiter Klick schaltet ihn aus. Das geht vor und während der Aufnahme.</li>
</ol>
<p>Alle 15 Sekunden entsteht ein Bild, aber nur, wenn sich etwas geändert hat. Nach <b>Stopp</b> wird daraus ein Video. Sichtbaren Text liest die App mit und zeigt ihn im Transkript als <em>Bildschirmtext</em>.</p>
<div class="box warn"><p><b>Achten Sie auf Vertrauliches.</b> Die Bilder zeigen alles, was auf dem Bildschirm zu sehen ist. Sie bleiben auf Ihrem Computer, sind dort aber nicht verschlüsselt.</p></div>
<h2 id="additional-info">Eine Notiz oder einen Screenshot einfügen</h2>
<p>Klappen Sie unter dem Transkript <b>Zusätzliche Informationen</b> auf. Dann:</p>
<ul><li>Notiz schreiben und <kbd>Enter</kbd> drücken,</li><li>Text oder Screenshot mit <kbd>Strg</kbd> + <kbd>V</kbd> einfügen,</li><li>oder eine Bilddatei hineinziehen.</li></ul>
<p>Der Eintrag steht im Transkript an der Stelle, an der Sie ihn hinzugefügt haben. Er ist deutlich als nicht gesprochen gekennzeichnet und hilft der Zusammenfassung bei Namen und Zahlen. <b>✕</b> entfernt ihn, zehn Sekunden lang geht das auch rückgängig.</p>
<h2 id="screens-more">Mehr dazu</h2>
<details><summary>Abstand, Qualität und Video einstellen</summary><div><p><b>Einstellungen › Bildschirme</b>: Abstand der Bilder (2 Sekunden bis 2 Minuten), Bildqualität, Video und Bildschirmtext. Um Platz zu sparen, können die Einzelbilder nach dem Video gelöscht werden.</p>
[[fig screen-settings.png | Die Einstellungen für Bildschirme.]]</div></details>
<details><summary>Wo landen Bilder und Screenshots?</summary><div><p>Im Ordner der Besprechung. Eingefügte Screenshots liegen dort im Unterordner <code>Add. Info</code>.</p></div></details>
<details><summary>Notizen vor dem Start oder nach Stopp</summary><div><p>Was Sie vorher eintragen, steht am Anfang der nächsten Aufnahme. Was Sie nach <b>Stopp</b> eintragen, kommt ans Ende.</p></div></details>
</article>

<article class="page" id="dictation" data-group="Diktat" data-nav="Diktieren">
<h1>In jedem Programm diktieren</h1>
<p class="lead">Der Text erscheint dort, wo Ihr Cursor steht: in E-Mails, Chats, Dokumenten.</p>
<ol class="steps">
<li><strong><kbd>Strg</kbd> + <kbd>Leertaste</kbd> drücken</strong>Unten am Bildschirm erscheint ein kleines Fenster. Warten Sie den kurzen Ton ab.</li>
<li><strong>Sprechen</strong>Sie sehen den Text schon beim Sprechen.</li>
<li><strong><kbd>Strg</kbd> + <kbd>Leertaste</kbd> noch einmal drücken</strong>Der Text wird eingefügt. Ihre Zwischenablage bleibt, wie sie war.</li>
</ol>
<div class="box"><p><b>Tipp:</b> Sie können die Tasten auch gedrückt halten, solange Sie sprechen.</p></div>
[[fig dictation-recording.png | Das Diktatfenster beim Sprechen, rechts die drei Schaltflächen.]]
<table><tr><th>Schaltfläche</th><th>Was sie tut</th></tr>
<tr><td><b>✕</b> oder <kbd>Esc</kbd></td><td>Bricht ab, nichts wird eingefügt.</td></tr>
<tr><td><b>✎</b></td><td>Beendet das Sprechen und öffnet die Prompts.</td></tr>
<tr><td><b>⏎</b></td><td>Beendet das Sprechen und fügt den Text ein.</td></tr></table>
<h2 id="dictation-prompt">Daraus eine E-Mail machen</h2>
<div class="two"><div>
<ol class="steps">
<li><strong><kbd>Strg</kbd> + <kbd>Alt</kbd> + <kbd>Leertaste</kbd> drücken</strong>Oder während eines Diktats auf ✎ klicken.</li>
<li><strong>Sprechen und beenden</strong>Reden Sie frei, Stichworte genügen.</li>
<li><strong>Prompt wählen</strong>Per Klick oder Zahl. <kbd>0</kbd> fügt den Text unverändert ein.</li>
<li><strong>Countdown abwarten</strong>Klicken Sie währenddessen an die richtige Stelle. <kbd>Enter</kbd> fügt sofort ein.</li>
</ol></div>
[[fig dictation-menu.png | Sechs Prompts, die Sie selbst anpassen können.]]</div>
<h2 id="dictation-more">Mehr dazu</h2>
<details><summary>Der ganze Ablauf als Bild</summary><div>[[wide diagram-dictation.png | Sprechen, dann unverändert einfügen oder vorher umschreiben lassen.]]</div></details>
<details><summary>Der Anfang meines Satzes fehlt</summary><div><p>Sprechen Sie erst nach dem Ton. Viele Mikrofone brauchen bis zu einer Sekunde, Bluetooth-Headsets etwa zwei. Danach bleibt das Mikrofon fünf Minuten offen, das nächste Diktat startet sofort.</p></div></details>
<details><summary>Das Fenster meldet Stille</summary><div><p>Seit sechs Sekunden kommt kein Ton an. Prüfen Sie, ob das Mikrofon stummgeschaltet, ausgesteckt oder ein anderes Gerät gewählt ist.</p></div></details>
<details><summary>Der Text wurde nicht eingefügt</summary><div><p>Es war kein Textfeld aktiv. Das Ergebnis liegt dann in der Zwischenablage: Klicken Sie an die richtige Stelle und drücken Sie <kbd>Strg</kbd> + <kbd>V</kbd>.</p>
[[fig dictation-countdown.png | Während des Countdowns können Sie die richtige Stelle anklicken.]]</div></details>
<details><summary>Diktieren während einer Aufnahme</summary><div><p>Das geht. Das Mikrofon der Aufnahme pausiert so lange, das Transkript vermerkt es.</p></div></details>
<details><summary>Frühere Diktate wiederfinden</summary><div><p><b>Einstellungen › Diktatverlauf</b> listet alle auf: anhören, erneut kopieren oder mit einem anderen Prompt umschreiben.</p></div></details>
<p>Tasten, Töne, Prompts und Schreibstil ändern Sie unter <a href="#dictation-options">Diktat anpassen</a>.</p>
</article>

<article class="page" id="dictation-options" data-group="Diktat" data-nav="Diktat anpassen">
<h1>Diktat an sich anpassen</h1>
<p class="lead">Tasten, Prompts und Schreibstil so einstellen, wie Sie arbeiten.</p>
<p class="jump"><span>Auf dieser Seite:</span> <a href="#options-keys">Tasten</a> <a href="#options-prompts">Prompts</a> <a href="#options-style">Schreibstil</a> <a href="#options-text">Text und Einfügen</a> <a href="#options-more">Mehr dazu</a></p>
<h2 id="options-keys">Andere Tasten</h2>
<p>Unter <b>Einstellungen › Diktat</b>. Die App prüft gleich, ob die Tasten frei sind. Dort legen Sie auch fest, ob Sie einmal drücken oder gedrückt halten möchten.</p>
<h2 id="options-prompts">Eigene Prompts</h2>
<p>Unter <b>Einstellungen › Prompts &amp; Stil</b> passen Sie die sechs Einträge des Menüs an. Ein Prompt ist einfach eine Anweisung, zum Beispiel:</p>
<div class="box"><p><b>Aufgabenliste:</b> Mache aus dem Text eine Liste von Aufgaben. Schreibe je Zeile eine Aufgabe, beginne mit einem Verb und lasse alles andere weg.</p></div>
<h2 id="options-style">Ihr Schreibstil</h2>
<p>Beschreiben Sie auf derselben Seite, wie Sie schreiben: Anrede, förmlich oder locker, kurze oder lange Sätze, Emojis ja oder nein. Prompts, in denen „in meinem Stil“ steht, richten sich danach.</p>
<h2 id="options-text">Text und Einfügen</h2>
<table><tr><th>Ich möchte …</th><th>Einstellung unter „Diktat“</th></tr>
<tr><td>Kein „äh“ und „ähm“ im Text</td><td>Zögerlaute entfernen (schon eingeschaltet)</td></tr>
<tr><td>Weniger Rechtschreibfehler</td><td>Rechtschreibung und falsch verstandene Wörter korrigieren. Dauert etwas länger, formuliert nichts um</td></tr>
<tr><td>Mehrere Diktate hintereinander</td><td>Leerzeichen nach dem Text</td></tr>
<tr><td>Chatnachrichten sofort senden</td><td>Enter nach dem Einfügen. Für jeden Prompt einzeln wählbar</td></tr>
<tr><td>Ruhe beim Sprechen</td><td>Lautsprecher stummschalten</td></tr>
<tr><td>Mehr Zeit vor dem Einfügen</td><td>Countdown: aus, 2, 3 oder 5 Sekunden</td></tr></table>
<h2 id="options-more">Mehr dazu</h2>
<details><summary>Das Diktat soll schneller starten</summary><div><p>Zwei Einstellungen helfen:</p><ul><li><b>Mikrofon nach einem Diktat offen halten</b> (Einstellungen › Diktat). Windows zeigt das Mikrofon so lange als belegt; Ton außerhalb eines Diktats wird sofort verworfen.</li><li>Wie lange die Modelle bereit bleiben (Einstellungen › Prompts &amp; Stil). Standard sind 10 Minuten; „nie entladen“ braucht dauerhaft mehr Arbeitsspeicher.</li></ul></div></details>
<details><summary>Fachbegriffe und Namen richtig schreiben</summary><div><p>Tragen Sie sie unter <b>Einstellungen › Glossar</b> ein, einen Begriff je Zeile. Das gilt auch für Besprechungen und Dateien.</p>
[[fig glossary.png | Das Glossar mit eigenen Begriffen.]]</div></details>
<details><summary>Alte Diktate automatisch löschen</summary><div><p>Jedes Diktat wird mit Ton und Text gespeichert. Unter <b>Einstellungen › Diktat</b> bestimmen Sie, ob nach 7, 30, 90 oder 365 Tagen gelöscht wird oder nur die neuesten bleiben. Standard: alle behalten.</p></div></details>
</article>

<article class="page" id="transcribe" data-group="Dateien" data-nav="Dateien transkribieren">
<h1>Vorhandene Aufnahmen in Text verwandeln</h1>
<p class="lead">Für Sprachmemos, Konferenzaufnahmen und Videos.</p>
<ol class="steps">
<li><strong>Dateien ins Fenster ziehen</strong>Oder in der erweiterten Ansicht oben auf <b>Dateien transkribieren</b> klicken. Mehrere auf einmal gehen auch.</li>
<li><strong>Auswählen, was Sie brauchen</strong>Modell, Sprecher erkennen und eine Zusammenfassung dazu.</li>
<li><strong>Start</strong>Sie sehen den Fortschritt je Datei. <b>Abbrechen</b> hält an.</li>
</ol>
<h2 id="transcribe-where">Wo landet das Ergebnis?</h2>
<p>Jede Datei bekommt einen eigenen Ordner mit Transkript und Zusammenfassung. Unter <b>Transkripte speichern in</b> wählen Sie den Ort: den Transkriptordner, den Ordner der Originaldatei oder einen anderen. Die App merkt sich Ihre Wahl.</p>
<h2 id="transcribe-more">Mehr dazu</h2>
<details><summary>Welche Formate gehen?</summary><div><p>MP3, WAV, M4A, FLAC, OGG, MP4, MKV, MOV, WEBM und andere gängige Formate.</p></div></details>
<details><summary>Kann ich gleichzeitig aufnehmen?</summary><div><p>Nein. Solange dieses Fenster offen ist, startet keine Aufnahme, und umgekehrt.</p></div></details>
<details><summary>Gilt das gewählte Modell auch für Besprechungen?</summary><div><p>Nein, nur für diesen Auftrag.</p></div></details>
</article>

<article class="page" id="files" data-group="Dateien" data-nav="Suchen und ablegen">
<h1>Besprechungen und Dateien wiederfinden</h1>
<p class="lead">Alle Besprechungen durchsuchen oder direkt den richtigen Ordner öffnen.</p>
<h2 id="files-search">Alle Besprechungen durchsuchen</h2>
<p><kbd>Strg</kbd> + <kbd>F</kbd> oder die Lupe oben im Fenster. Gefunden wird, was alle Ihre Wörter enthält, in Transkripten, Übersetzungen, Zusammenfassungen, Bildschirmtext und Themen. Setzen Sie eine feste Wendung in Anführungszeichen.</p>
[[fig search.png | Links die gefundenen Besprechungen, rechts die Stellen.]]
<h2 id="files-folders">Ein Ordner je Besprechung</h2>
<p>Das Ordnersymbol mit dem Stapel öffnet alle Aufnahmen, der geöffnete Ordner über dem Transkript die aktuelle. Der Name besteht aus Datum, Uhrzeit, Thema und Dauer, zum Beispiel <code>…_Atlas (75 min)</code>. Darin liegt:</p>
<table><tr><th>Datei</th><th>Inhalt</th></tr>
<tr><td><code>.mp3</code></td><td>Der Ton: links Ihr Mikrofon, rechts Computer-Audio</td></tr>
<tr><td><code>.txt</code></td><td>Das Transkript. Am Ende des Namens steht das Modell</td></tr>
<tr><td><code>.translation-….txt</code></td><td>Die Übersetzung, mit der Sprache im Namen</td></tr>
<tr><td><code>.summary.txt</code></td><td>Die Zusammenfassung</td></tr>
<tr><td><code>.mp4</code>, <code>.screen-ocr.txt</code></td><td>Bildschirmvideo und gelesener Bildschirmtext</td></tr>
<tr><td><code>Add. Info</code></td><td>Eingefügte Screenshots</td></tr></table>
<h2 id="files-where">Was wo gespeichert wird</h2>
<p>Alles liegt im Ordner <code>Portable</code>, neben der App:</p>
<table><tr><th>Ort</th><th>Inhalt</th></tr>
<tr><td><code>Transcripts</code></td><td>Besprechungen, Diktate im Unterordner <code>Dictations</code></td></tr>
<tr><td><code>tka-Scribe.json</code></td><td>Ihre Einstellungen</td></tr>
<tr><td><code>glossary.txt</code></td><td>Ihr Glossar</td></tr>
<tr><td><code>voice-profiles.json</code>, <code>voice-samples</code></td><td>Stimmprofile und kurze Stimmproben. Behandeln Sie sie so vertraulich wie Ihre Aufnahmen</td></tr>
<tr><td><code>models</code></td><td>Die Modelle</td></tr>
<tr><td><code>Manual</code></td><td>Diese Anleitung</td></tr></table>
<p>Bei der installierten Version liegen Ihre Daten unter <code>%LOCALAPPDATA%\tka-Scribe</code>.</p>
<h2 id="files-more">Mehr dazu</h2>
<details><summary>Aufnahmen an einem anderen Ort speichern</summary><div><p><b>Einstellungen › Allgemein</b>, Abschnitt „Gemeinsamer Ordner“. Liegt der Ordner neben der App, wandert er beim Verschieben mit.</p></div></details>
<details><summary>Was bedeutet <code>_part1-3</code> im Namen?</summary><div><p>Teil 1 von 3. Lange Aufnahmen werden alle 30 Minuten geteilt. Während der Aufnahme heißen die Teile nur <code>_part1</code>, <code>_part2</code>.</p></div></details>
<details><summary>Große Dateien während der Aufnahme</summary><div><p>Bis zum Speichern liegen Arbeitsdateien im Ordner, etwa 230 MB je Stunde. Nach einem Absturz macht die App daraus beim nächsten Start eine MP3.</p></div></details>
<details><summary>Die Einstellungsdatei ist beschädigt</summary><div><p>Die App überschreibt sie nicht, sondern sichert sie als <code>.corrupt-…json</code> und beginnt mit den Standardwerten.</p></div></details>
</article>

<article class="page" id="models" data-group="Einrichten" data-nav="Modelle wählen">
<h1>Das passende Modell wählen</h1>
<p class="lead">Die mitgelieferten Modelle reichen für den Anfang. Wechseln Sie erst, wenn Ihnen etwas fehlt.</p>
<p class="jump"><span>Auf dieser Seite:</span> <a href="#models-text">Transkription</a> <a href="#models-summary">Zusammenfassung</a> <a href="#models-translation">Übersetzung</a> <a href="#models-change">Wechseln, laden, löschen</a></p>
<h2 id="models-text">Transkription</h2>
<table><tr><th>Ich möchte …</th><th>Modell</th><th>Download</th></tr>
<tr><td>Deutsch und Englisch, ohne etwas einzustellen</td><td><b>Parakeet Ultra</b> (Standard, 25 Sprachen)</td><td>enthalten</td></tr>
<tr><td>Sehr klein und schnell</td><td><b>TinyASR</b> (74 Sprachen)</td><td>30–40 MB je Sprachpaket</td></tr>
<tr><td>Hohe Genauigkeit, 14 Sprachen</td><td><b>Cohere Transcribe 2</b></td><td>2,4 GB</td></tr>
<tr><td>Eine Sprache, die sonst fehlt</td><td><b>Whisper Large v3</b> (99 Sprachen)</td><td>1,1 GB</td></tr>
<tr><td>Alles direkt auf Englisch</td><td><b>Whisper Medium</b></td><td>optional</td></tr></table>
<details><summary>Weitere Transkriptionsmodelle</summary><div><ul><li><b>Cohere Transcribe 2 Nano</b>: dieselben 14 Sprachen, kleiner (0,5 GB), laut Hersteller etwas weniger genau.</li><li><b>Qwen3-ASR 1.7B</b>: 30 Sprachen, Genauigkeit vor Tempo.</li><li><b>Nemotron 3.5</b>: sehr geringe Verzögerung, nutzt Ihr Glossar schon beim Zuhören.</li><li><b>Whisper Base</b>: wie Medium, kleiner und schneller.</li><li><b>Parakeet TDT v3</b>: die Standardalternative von NVIDIA.</li></ul></div></details>
<details><summary>TinyASR: Sprachen auswählen</summary><div><p>Klicken Sie auf der Karte auf <b>Sprachen …</b> und wählen Sie nur, was in Ihren Besprechungen vorkommt. Das spart Platz, und die Sprache wird sicherer erkannt. Größere Modelle sind genauer.</p></div></details>
<h2 id="models-summary">Zusammenfassung und Diktat-Prompts</h2>
<table><tr><th>Stufe</th><th>Modell</th><th>Größe</th></tr>
<tr><td>Schnell</td><td><b>Qwen3.5 2B</b></td><td>1,3 GB, enthalten</td></tr>
<tr><td>Mittel, gut für Diktate</td><td><b>Qwen3.5 4B</b></td><td>2,7 GB</td></tr>
<tr><td>Ausgewogen, empfohlen</td><td><b>Qwen3.5 9B</b></td><td>5,7 GB</td></tr>
<tr><td>Hohe Qualität, etwa 16 GB RAM</td><td><b>Qwen3.6 35B-A3B</b></td><td>17,7 GB</td></tr>
<tr><td>Groß, am besten mit Grafikkarte</td><td><b>Ternary Bonsai 2.5 27B</b></td><td>7,7 GB</td></tr></table>
<h2 id="models-translation">Übersetzung</h2>
<p><b>TranslateGemma 4B</b> ist enthalten. <b>TranslateGemma 12B</b> (7,3 GB) ist genauer und langsamer.</p>
<h2 id="models-change">Wechseln, laden, löschen</h2>
<div class="two"><div>
<ol class="steps">
<li><strong>Modell unten im Fenster anklicken</strong>Oben steht das verwendete, darunter die empfohlenen und die übrigen installierten.</li>
<li><strong>Anderes Modell anklicken</strong>Ist es noch nicht installiert, startet der Download. Sie können ihn anhalten und später fortsetzen.</li>
</ol>
<p>Während einer Aufnahme ist das Transkriptionsmodell gesperrt. Drücken Sie vorher <b>Stopp</b>.</p>
<p>Der Papierkorb an der Karte löscht ein Modell nach Rückfrage. Das Standardmodell und das gerade verwendete Transkriptionsmodell bleiben geschützt.</p></div>
[[fig model-menu-light.png | Auf jeder Karte: Qualität, Geschwindigkeit und Größe.]]</div>
<details><summary>Alle Modelle auf einer Seite verwalten</summary><div><p><b>Einstellungen › Modelle</b> zeigt je Aufgabe einen Reiter, mit Herunterladen und Löschen.</p>
[[fig models-settings.png | Einstellungen › Modelle.]]</div></details>
</article>

<article class="page" id="settings" data-group="Einrichten" data-nav="Einstellungen">
<h1>Was Sie wo einstellen</h1>
<p class="lead">Das Zahnrad oben rechts oder <kbd>Strg</kbd> + <kbd>,</kbd> öffnet die Einstellungen. Änderungen gelten mit <b>Übernehmen</b>.</p>
<p class="jump"><span>Auf dieser Seite:</span> <a href="#settings-look">Aussehen und Start</a> <a href="#settings-recording">Aufnahme</a> <a href="#settings-dictation">Diktat</a> <a href="#settings-models">Leistung</a> <a href="#settings-more">Mehr dazu</a></p>
<h2 id="settings-look">Aussehen und Start</h2>
<table><tr><th>Ich möchte …</th><th>Seite „Allgemein“</th></tr>
<tr><td>Andere Farben</td><td>Farbschema: A Orange/Blau, B Schwarz/Grau, C Petrol/Amber</td></tr>
<tr><td>Hell oder dunkel</td><td>Darstellung, auf Wunsch wie in Windows</td></tr>
<tr><td>Englisch oder Deutsch</td><td>Programmsprache</td></tr>
<tr><td>Mehr Platz für das Transkript</td><td>Abstände: Kompakt</td></tr>
<tr><td>Beim Anmelden starten</td><td>Mit Windows starten. Die App wartet dann im Infobereich</td></tr>
<tr><td>Einen anderen Speicherort</td><td>Gemeinsamer Ordner</td></tr></table>
<h2 id="settings-recording">Aufnahme</h2>
<table><tr><th>Ich möchte …</th><th>Seite</th></tr>
<tr><td>Dateien, Teillänge, Pegel, Echo, Anrufhinweis, Wachhalten</td><td>Aufnahme</td></tr>
<tr><td>Eigene Anweisung für Zusammenfassungen</td><td>Besprechungszusammenfassung</td></tr>
<tr><td>Stimmen verwalten</td><td>Sprecher</td></tr>
<tr><td>Abstand und Qualität der Bildschirmbilder</td><td>Bildschirme</td></tr>
<tr><td>Namen und Fachbegriffe</td><td>Glossar</td></tr></table>
[[fig recording-settings.png | Die Seite „Aufnahme“.]]
<h2 id="settings-dictation">Diktat</h2>
<table><tr><th>Ich möchte …</th><th>Seite</th></tr>
<tr><td>Tasten, Töne, Countdown, Einfügen</td><td>Diktat</td></tr>
<tr><td>Prompts und Schreibstil</td><td>Prompts &amp; Stil</td></tr>
<tr><td>Frühere Diktate</td><td>Diktatverlauf</td></tr></table>
<h2 id="settings-models">Leistung</h2>
<p>Auf der Seite <b>Modelle</b>, je Aufgabe in einem eigenen Reiter:</p>
<table><tr><th>Einstellung</th><th>Bedeutung</th></tr>
<tr><td>Prozessor</td><td>Auto, CPU oder GPU. Auto ist fast immer richtig: Es misst einmal je Modell, was auf diesem PC schneller ist</td></tr>
<tr><td>Verarbeitungsintensität</td><td>Wie stark der PC für Zusammenfassung und Übersetzung ausgelastet wird</td></tr>
<tr><td>Kontextgröße</td><td>Wie viel Text das Modell auf einmal überblickt. Mehr braucht mehr Arbeitsspeicher</td></tr>
<tr><td>Nachdenken</td><td>Das Modell überlegt länger, bevor es schreibt (Standard: aus)</td></tr>
<tr><td>Speicherreservierung</td><td>Weniger Rechenschritte belegen weniger Speicher; der Text bleibt gleich</td></tr></table>
[[fig summary-settings.png | Die Einstellungen des Zusammenfassungsmodells im dunklen Modus.]]
<h2 id="settings-more">Mehr dazu</h2>
<details><summary>Etwas auf den Standard zurücksetzen</summary><div><p>In jeder Liste ist der Standard mit <em>(Standard)</em> gekennzeichnet. <b>Auf Standard zurücksetzen</b> gilt nur für das gewählte Modell.</p></div></details>
<details><summary>Was steht unter „Info“?</summary><div><p>Version, Ordner, alle Tastenkürzel und die Lizenzen.</p></div></details>
<details><summary>Größere Schrift in allen Fenstern</summary><div><p>Die App übernimmt die in Windows eingestellte Textgröße.</p></div></details>
</article>

<article class="page" id="update" data-group="Einrichten" data-nav="Aktualisieren">
<h1>Aktualisieren und umziehen</h1>
<p class="lead">Einstellungen, Glossar, Aufnahmen und Modelle bleiben dabei erhalten.</p>
<ol class="steps">
<li><strong>Nach Updates suchen</strong>Die Schaltfläche steht unten rechts neben der Version.</li>
<li><strong>Neue Version anklicken</strong>Gibt es eine, erscheint sie dort farbig. Sie sehen dann, was neu ist.</li>
<li><strong>Herunterladen und installieren</strong>Die App prüft den Download, schließt sich, tauscht das Programm aus und startet neu.</li>
</ol>
[[fig update-window.png | Das Fenster mit den Neuerungen.]]
<div class="box"><p><b>Nicht während einer Aufnahme.</b> Beenden Sie sie vorher mit <b>Stopp</b>.</p></div>
<h2 id="update-auto">Automatisch suchen lassen</h2>
<p>Unter <b>Einstellungen › Allgemein</b> schalten Sie eine Suche einmal am Tag ein. Installiert wird nur, wenn Sie es bestätigen.</p>
[[fig update-available.png | Eine neue Version erscheint neben der Versionsnummer.]]
<h2 id="update-move">Den Ordner verschieben</h2>
<p>Beenden Sie die App und verschieben Sie den ganzen Ordner. Nur <b>Mit Windows starten</b> müssen Sie danach neu einschalten.</p>
<h2 id="update-more">Mehr dazu</h2>
<details><summary>Was wird dabei übertragen?</summary><div><p>Nur die Anfrage an GitHub, ob es eine neue Version gibt. Keine Nutzerdaten. Der Download wird mit seiner veröffentlichten Prüfsumme (SHA-256) verglichen.</p></div></details>
<details><summary>Mit dem vollständigen ZIP aktualisieren</summary><div><p>Beenden Sie die App und ersetzen Sie im Ordner <code>Portable</code> nur <code>Program</code>, <code>Manual</code> und <code>tka-Scribe.exe</code> durch die neuen. Entpacken Sie das ZIP nicht über den alten Ordner: Es enthält Standardeinstellungen und ein leeres Glossar.</p></div></details>
<details><summary>Was hat sich geändert?</summary><div><p>Ein Klick auf die Versionsnummer unten rechts öffnet das Änderungsprotokoll.</p>
[[fig changelog.png | Das Änderungsprotokoll.]]</div></details>
</article>

<article class="page" id="faq" data-group="Hilfe" data-nav="Probleme lösen">
<h1>Probleme lösen</h1>
<p class="lead">Klicken Sie auf das, was Sie gerade sehen.</p>
<p class="jump"><span>Auf dieser Seite:</span> <a href="#faq-recording">Aufnahme und Transkript</a> <a href="#faq-text">Zusammenfassung und Diktat</a> <a href="#faq-app">App und PC</a></p>
<h2 id="faq-recording">Aufnahme und Transkript</h2>
<details id="faq-no-text"><summary>Es erscheint kein Text</summary><div><ol><li>Ist die Quelle angehakt?</li><li>Bewegt sich der Pegel daneben? Wenn nicht, wählen Sie ein anderes Gerät.</li><li>Ist es der erste Start? Dann kann das Laden einige Minuten dauern.</li><li>Steht im Fenster <em>● Kein Transkript</em>? Klicken Sie im Hinweis auf <b>Erkennung neu starten</b>.</li></ol></div></details>
<details id="faq-audio"><summary>Computer-Audio fehlt</summary><div><p>Unter <b>Computer-Audio</b> muss das Gerät stehen, über das Sie die Besprechung hören. Im Zweifel <b>Windows-Standardgerät</b> wählen.</p></div></details>
<details id="faq-english"><summary>Alles ist auf Englisch</summary><div><ul><li><b>Das Transkript:</b> Whisper Medium und Base übersetzen immer ins Englische. Wählen Sie Parakeet Ultra.</li><li><b>Die Oberfläche:</b> Einstellungen › Allgemein › Programmsprache.</li></ul></div></details>
<details id="faq-bluetooth"><summary>Ein Bluetooth-Gerät ist ausgefallen</summary><div><p>Die App verbindet sich möglichst von selbst neu. Der Ton aus der Zwischenzeit fehlt.</p></div></details>
<h2 id="faq-text">Zusammenfassung und Diktat</h2>
<details id="faq-no-model"><summary>„Kein Modell ausgewählt“</summary><div><p>Es ist kein Modell für Zusammenfassungen installiert. Klicken Sie unten auf <b>Zusammenfassung</b> und wählen Sie eines aus. Das Transkript ist davon nicht betroffen.</p></div></details>
<details id="faq-language"><summary>Die Zusammenfassung ist in der falschen Sprache</summary><div><p>Wählen Sie in den Optionen statt <b>Auto</b> eine feste Sprache und klicken Sie auf <b>Alles neu erstellen</b>.</p></div></details>
<details id="faq-prompt"><summary>Ein Diktat-Prompt dauert lange</summary><div><p>Wählen Sie ein kleineres Zusammenfassungsmodell. <a href="#models-summary">Modelle vergleichen</a></p></div></details>
<details id="faq-muted"><summary>Nach einem Diktat bleiben die Lautsprecher stumm</summary><div><p>Das passiert nur, wenn das Programm während eines Diktats abbricht. Schalten Sie den Ton in Windows wieder ein.</p></div></details>
<h2 id="faq-app">App und PC</h2>
<details id="faq-gone"><summary>Die App ist verschwunden</summary><div><p>Sie läuft im Infobereich weiter, unten rechts neben der Uhr. Doppelklicken Sie auf das Symbol oder starten Sie die App noch einmal.</p></div></details>
<details id="faq-slow"><summary>Es ist langsam, oder der Arbeitsspeicher ist knapp</summary><div><p>Schließen Sie andere Programme. Hilft das nicht, wählen Sie ein kleineres Modell oder einen größeren Abstand zwischen den Zusammenfassungen. Die Warnung vor knappem Speicher ist eine Schätzung; das Modell wird trotzdem geladen.</p></div></details>
<details id="faq-blocked"><summary>„Windows did not allow tka-Scribe to start“</summary><div><p>Windows, das Virenschutzprogramm oder eine Firmenregel hat das Programm blockiert.</p><ol><li>Entpacken Sie das ZIP in einen lokalen Ordner, zum Beispiel <code>C:\Tools\tka-Scribe</code>.</li><li>Sehen Sie unter <b>Windows-Sicherheit › Schutzverlauf</b> nach.</li><li>Fragen Sie auf einem Firmengerät Ihre IT-Abteilung. Einzelheiten stehen in <code>%LOCALAPPDATA%\tka-Scribe\launcher-errors.txt</code>.</li></ol></div></details>
<h2 id="faq-else">Nichts davon hilft?</h2>
<p>Fragen Sie den <a href="#helper">Scribe Helper</a>, die kleine Figur oben im Fenster. Für eine Fehlermeldung legt <b>Einstellungen › Allgemein › Diagnose kopieren</b> die nötigen Angaben in die Zwischenablage, ohne Transkripte oder Namen.</p>
</article>

<article class="page" id="shortcuts" data-group="Hilfe" data-nav="Tastenkürzel">
<h1>Tastenkürzel</h1>
<p class="lead">Die beiden Diktatkürzel gelten in jedem Programm, die übrigen nur in tka-Scribe.</p>
<h2 id="shortcuts-everywhere">In jedem Programm</h2>
<table><tr><th>Tasten</th><th>Wirkung</th></tr>
<tr><td><kbd>Strg</kbd> + <kbd>Leertaste</kbd></td><td>Diktieren und einfügen</td></tr>
<tr><td><kbd>Strg</kbd> + <kbd>Alt</kbd> + <kbd>Leertaste</kbd></td><td>Diktieren und mit einem Prompt umschreiben</td></tr>
<tr><td><kbd>Esc</kbd></td><td>Diktat abbrechen</td></tr></table>
<p>Beide Diktatkürzel können Sie unter <b>Einstellungen › Diktat</b> ändern.</p>
<h2 id="shortcuts-app">In tka-Scribe</h2>
<table><tr><th>Tasten</th><th>Wirkung</th></tr>
<tr><td><kbd>F1</kbd></td><td>Diese Anleitung öffnen</td></tr>
<tr><td><kbd>Strg</kbd> + <kbd>,</kbd></td><td>Einstellungen öffnen</td></tr>
<tr><td><kbd>Strg</kbd> + <kbd>F</kbd></td><td>Alle Besprechungen durchsuchen. In dieser Anleitung: zum Suchfeld</td></tr>
<tr><td><kbd>Strg</kbd> + <kbd>V</kbd></td><td>Text oder Screenshot unter „Zusätzliche Informationen“ einfügen</td></tr>
<tr><td><kbd>Strg</kbd> + <kbd>Z</kbd></td><td>Letztes Entfernen rückgängig machen, solange es angeboten wird</td></tr>
<tr><td><kbd>Esc</kbd></td><td>Fenster schließen</td></tr></table>
</article>

<article class="page" id="helper" data-group="Hilfe" data-nav="Scribe Helper">
<h1>Die App selbst fragen</h1>
<p class="lead">Die kleine Figur oben im Fenster beantwortet Fragen zur Bedienung, in der Sprache, in der Sie fragen.</p>
<div class="two"><div>
<ol class="steps">
<li><strong>Figur anklicken</strong>Der Chat öffnet sich direkt darunter.</li>
<li><strong>Frage eintippen</strong>Zum Beispiel „Wie starte ich die Übersetzung?“. <kbd>Enter</kbd> schickt sie ab. Nachfragen wie „und auf Englisch?“ gehen auch.</li>
<li><strong>Zur Einstellung springen</strong>Geht es um eine Einstellung, führt ein Knopf unter der Antwort direkt dorthin.</li>
</ol>
<p><b>✕</b> oder <kbd>Esc</kbd> schließt den Chat. Beim nächsten Öffnen beginnt ein neues Gespräch.</p></div>
[[fig helper-chat.png | Eine Frage und die Antwort mit ihrer Hilfenotiz.]]</div>
<h2 id="helper-check">Die Antwort prüfen</h2>
<p><b>Hilfenotiz anzeigen</b> zeigt den geprüften Text, aus dem die Antwort stammt. Im Zweifel gilt die Notiz.</p>
<h2 id="helper-more">Mehr dazu</h2>
<details><summary>Woher weiß der Helfer das?</summary><div><p>Die App sucht passende Hilfenotizen heraus, und das lokale Zusammenfassungsmodell formuliert daraus eine Antwort. Es kennt auch Ihre aktuellen Einstellungen, zum Beispiel Ihre Tastenkürzel. Nichts verlässt Ihren Computer.</p></div></details>
<details><summary>Wie zuverlässig ist er?</summary><div><p>Kleine Modelle (2B und 4B) machen häufiger Fehler; der Chat weist darauf hin. Mit Qwen3.5 9B oder größer sind die Antworten besser. Ohne Modell zeigt er die passende Notiz im Wortlaut.</p></div></details>
<details><summary>Und wenn die Frage nichts mit der App zu tun hat?</summary><div><p>Dann bekommen Sie eine Antwort, die nicht ganz ernst gemeint ist. Verlassen Sie sich bitte nicht darauf.</p></div></details>
<details><summary>Warum bewegt sich die Figur?</summary><div><p>Damit Sie sie finden. Ab und zu zeigt sie ein kleines Kunststück. Sind Animationen in Windows ausgeschaltet, bleibt sie ruhig.</p></div></details>
</article>

<article class="page" id="limits" data-group="Hilfe" data-nav="Datenschutz und Grenzen">
<h1>Was auf Ihrem Computer bleibt</h1>
<p class="lead">Ton, Text und Bilder verlassen Ihren Computer nicht.</p>
<h2 id="limits-internet">Wann das Internet gebraucht wird</h2>
<ul><li>Zum Herunterladen von Modellen und Updates.</li><li>Für die Suche nach Updates: eine Anfrage an GitHub, ohne Nutzerdaten.</li></ul>
<p>Alles andere funktioniert offline.</p>
<h2 id="limits-stored">Was gespeichert wird</h2>
<ul><li>Besprechungen, Diktate und Stimmproben liegen unverschlüsselt in Ihrem Ordner. Behandeln Sie sie wie andere persönliche Dateien.</li><li>Löschen können Sie sie im Explorer, Diktate auch im Diktatverlauf und Stimmen unter <b>Einstellungen › Sprecher</b>.</li><li>Technische Diagnosedaten enthalten keine Transkripte und keinen Ton.</li></ul>
<h2 id="limits-check">Wo die KI sich irrt</h2>
<p>Transkripte, Zusammenfassungen, Übersetzungen und umgeschriebene Diktate können Wörter, Sprachen und Fakten falsch wiedergeben. Prüfen Sie Wichtiges an der Aufnahme.</p>
<ul><li>Sprecher: Das Stimmmodell wurde mit englischer Sprache trainiert. Wie gut es deutsche Besprechungen zuordnet, ist nicht gemessen.</li><li>Zeitangaben beim Diktat und der angezeigte Speicherbedarf der Modelle sind Schätzungen.</li></ul>
<h2 id="limits-tested">Was nicht geprüft wurde</h2>
<ul><li>Getestet ist die App unter Windows 11 (x64). Andere Windows-Versionen und viele Grafikkarten sind nicht geprüft.</li><li>Für diese Version gab es keinen längeren Praxistest mit einer echten Besprechung.</li><li>Gespeicherte Dateien haben auch in der deutschen Oberfläche englische Namen und Kopfzeilen. Einzelne seltene Meldungen können englisch erscheinen.</li></ul>
</article>

<article class="page" id="technical" data-group="Hilfe" data-nav="Technik und Begriffe">
<h1>Technik und Begriffe</h1>
<p class="lead">Zum Nachschlagen. Für die tägliche Nutzung brauchen Sie nichts davon.</p>
<p class="jump"><span>Auf dieser Seite:</span> <a href="#terms">Begriffe</a> <a href="#technical-measured">Messwerte</a> <a href="#technical-whisper">Whisper</a> <a href="#technical-processor">Prozessor und Grafikkarte</a> <a href="#name">Der Name</a></p>
<h2 id="terms">Begriffe</h2>
<table><tr><th>Begriff</th><th>Bedeutung</th></tr>
<tr><td>Transkription</td><td>Sprache in Text verwandeln</td></tr>
<tr><td>Transkriptionsmodell</td><td>Das Modell, das mitschreibt, zum Beispiel Parakeet Ultra</td></tr>
<tr><td>Zusammenfassungsmodell</td><td>Das Sprachmodell für Zusammenfassungen, Diktat-Prompts und Scribe Helper</td></tr>
<tr><td>Übersetzungsmodell</td><td>TranslateGemma, für die zweite Spalte</td></tr>
<tr><td>Computer-Audio</td><td>Alles, was der Computer abspielt, zum Beispiel die anderen in einer Konferenz</td></tr>
<tr><td>Prompt</td><td>Eine Anweisung, wie Ihr Diktat umgeschrieben wird</td></tr>
<tr><td>Themenzusatz</td><td>Ein Thema, das an alle Dateinamen einer Aufnahme gehängt wird</td></tr>
<tr><td>Glossar</td><td>Ihre Liste mit Namen und Fachbegriffen</td></tr>
<tr><td>Infobereich</td><td>Die kleinen Symbole unten rechts neben der Uhr</td></tr></table>
<h2 id="technical-measured">Messwerte</h2>
<p>Auf dem Entwicklungs-PC mit 16 Kernen. Auf Ihrem Gerät sind die Werte anders.</p>
<table><tr><th>Was</th><th>Dauer</th></tr>
<tr><td>Erste Zusammenfassung, deutsches Testgespräch, 4 Threads</td><td>Qwen3.5 2B: 23 s · 9B: 84 s · 35B: 85 s</td></tr>
<tr><td>Arbeitsspeicher dabei höchstens</td><td>1,7 GB · 5,8 GB · 15,5 GB</td></tr>
<tr><td>Übersetzung mit TranslateGemma 4B</td><td>2 bis 3 s je Satz, etwa 6,5 s für 300 Zeichen</td></tr>
<tr><td>Scribe Helper mit Qwen3.5 2B</td><td>Erste Wörter nach etwa 1 s (Grafikkarte)</td></tr></table>
<h2 id="technical-whisper">Wie Whisper arbeitet</h2>
<ul><li>Whisper Medium und Base hören in Abschnitten von bis zu 6 und 4 Sekunden und übersetzen direkt ins Englische. Whisper Large v3 behält die Originalsprache, mit bis zu 10 Sekunden je Abschnitt.</li><li>Ein Sprachdetektor prüft vorher, ob überhaupt gesprochen wird. Wiederholt sich eine Ausgabe auffällig, wird sie einmal nachgeprüft.</li><li>Längere Abschnitte geben mehr Zusammenhang, aber auch mehr Verzögerung.</li></ul>
<div class="two pair">[[fig whisper-main.png | Eine Übersetzung mit Whisper ist als solche gekennzeichnet.]]
[[fig whisper-settings.png | Abschnittslänge, Pausen und CPU-Threads.]]</div>
<h2 id="technical-processor">Prozessor oder Grafikkarte</h2>
<p>Mit <b>Auto</b> misst die App jedes Modell einmal auf diesem PC, für Transkription, Zusammenfassung und Übersetzung, und merkt sich den schnelleren Weg. Sie nimmt dafür künstliche Sprache und erfundenen Text, bei der ersten Nutzung oder wenn sie nichts zu tun hat, nie während einer Aufnahme. Ist der Speicher der Grafikkarte für ein Zusammenfassungs- oder Übersetzungsmodell zu klein, bleibt ein Teil des Modells auf dem Prozessor. Fällt die Grafikkarte aus, wechselt die App zum Prozessor. Die Ergebnisse liegen unter <code>Program/diagnostics</code>.</p>
<h2 id="name">Warum „Scribe“?</h2>
<p>Ein Scribe, ein Schreiber, schrieb früher für andere: Er kopierte Texte, führte Register, verfasste Briefe und hielt fest, was in Räten und Gerichten gesagt wurde. tka-Scribe macht dasselbe auf Ihrem Computer, und wie ein guter Schreiber ist es verschwiegen.</p>
</article>
'''
