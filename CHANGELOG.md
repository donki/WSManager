# Changelog — sOC WSManager

## 2027.1.1.0 — Francés, italiano y portugués de Brasil

**Español**

- **La aplicación está en cinco idiomas** (General §7): a español e inglés se suman francés, italiano y
  portugués de Brasil, también en la guía, las novedades y el aviso legal. La primera vez se usa el
  idioma de Windows si es uno de los cinco (cualquier portugués lleva al de Brasil); si no, inglés.
- El selector enseña los cinco, cada uno con su bandera y su nombre en su idioma.
- También los textos de la línea de órdenes y del Visor de eventos; la pregunta de confirmación acepta
  el sí de los cinco idiomas (antes ponía siempre «[s/N]», también en inglés).
- Pruebas: las cinco tablas con las mismas claves y los mismos huecos, la detección y el selector.

**English**

- **The app speaks five languages** (General §7): French, Italian and Brazilian Portuguese join Spanish
  and English, also in the guide, the release notes and the legal notice. The first time, the Windows
  language is used if it is one of the five (any Portuguese leads to Brazilian); otherwise, English.
- The selector shows all five, each with its flag and its name in its own language.
- Also the command line and Event Viewer texts; the confirmation question accepts the yes of the five
  languages (it used to show “[s/N]” even in English).
- Tests: the five tables with the same keys and placeholders, the detection and the selector.

**Français**

- **L'application parle cinq langues** : le français, l'italien et le portugais du Brésil s'ajoutent à
  l'espagnol et à l'anglais, y compris dans le guide, les nouveautés et les mentions légales. La
  première fois, la langue de Windows est utilisée si elle en fait partie ; sinon, l'anglais.
- Le sélecteur affiche les cinq langues, chacune avec son drapeau et son nom.
- Aussi les textes de la ligne de commande et de l'Observateur d'événements ; la question de
  confirmation accepte le oui des cinq langues.

**Italiano**

- **L'applicazione parla cinque lingue**: francese, italiano e portoghese brasiliano si aggiungono a
  spagnolo e inglese, anche nella guida, nelle novità e nell'avviso legale. La prima volta si usa la
  lingua di Windows se è una delle cinque; altrimenti, l'inglese.
- Il selettore mostra le cinque lingue, ognuna con la sua bandiera e il suo nome.
- Anche i testi della riga di comando e del Visualizzatore eventi; la domanda di conferma accetta il
  sì delle cinque lingue.

**Português (Brasil)**

- **O aplicativo fala cinco idiomas**: francês, italiano e português do Brasil se juntam ao espanhol e
  ao inglês, também no guia, nas novidades e no aviso legal. Na primeira vez é usado o idioma do
  Windows, se for um dos cinco; senão, o inglês.
- O seletor mostra os cinco idiomas, cada um com sua bandeira e seu nome.
- Também os textos da linha de comando e do Visualizador de Eventos; a pergunta de confirmação aceita
  o sim dos cinco idiomas.

## 2026.12.29.0 — Sin el aviso «Imagen incorrecta» · No more "Bad Image" message

**Español**

- Al arrancar, WPF cargaba `tpcps.dll`, de los componentes táctiles antiguos de Windows. Si un antivirus la
  bloqueaba, Windows enseñaba «Imagen incorrecta» (0xc0000022). La aplicación usa ahora los mensajes de
  puntero de Windows, que no la necesitan; el táctil y el lápiz siguen disponibles.

**English**

- At startup WPF loaded `tpcps.dll`, from the old Windows touch components. If an antivirus blocked it,
  Windows showed "Bad Image" (0xc0000022). The app now uses Windows pointer messages, which do not need it;
  touch and pen are still available.

## 2026.12.7.0 — Menú de los cuadros de texto · Text-box menu

**Español**

- **Botón derecho en los cuadros de texto** (nombre del servicio, ruta, argumentos, buscar…): Cortar,
  Copiar, Pegar y Seleccionar todo, con sus iconos, en el idioma de la aplicación y con el aspecto de
  los demás menús, en claro y en oscuro, en vez del menú gris de Windows. La lista de servicios sigue
  sin menú.

**English**

- **Right-click on text boxes** (service name, path, arguments, search…): Cut, Copy, Paste and Select
  all, with their icons, in the app's language and with the look of the other menus, in light and
  dark, instead of the grey Windows menu. The service list still has no menu.

## 2026.12.6.0 — Letra grande y paradas en rojo · Large text and stops in red

**Español**

- Con la letra grande de Windows (Accesibilidad › Tamaño del texto) las ventanas, los menús y los
  desplegables se amplían igual, sin cortar nada.
- Un servicio que se ha parado sin que nadie lo pidiera sale con el punto rojo en la lista y en el
  menú del icono junto al reloj hasta que vuelve a arrancar.
- El aviso de «Servicios importados» es informativo, ya no de advertencia.
- Pruebas: `tools\cobertura.ps1 -Real` (como administrador) hace la prueba real y la mide junto con
  el banco; en Debug, `SOC_SANDBOX_TRAY` pone el icono de la bandeja en el modo aislado.

**English**

- With Windows large text (Accessibility › Text size) the windows, menus and drop-downs grow the
  same way, with nothing cut off.
- A service that stopped without anyone asking shows a red dot in the list and in the menu of the
  icon next to the clock until it starts again.
- The "Services imported" notice is informative, no longer a warning.
- Tests: `tools\cobertura.ps1 -Real` (as administrator) runs the real test and measures it together
  with the bench; in Debug, `SOC_SANDBOX_TRAY` adds the tray icon to the sandbox mode.

## 2026.10.16.0 — Menús · Menus

**Español**

- Los menús tienen el mismo aspecto que en el resto de aplicaciones sOC: «Parar» sale en rojo y el
  estado de cada servicio en el menú del icono junto al reloj es un icono de color.

**English**

- The menus look the same as in the rest of the sOC apps: "Stop" is shown in red and the state of
  each service in the menu of the icon next to the clock is a coloured icon.

## 2026.10.1.0 — Primera versión · First version

**Español**

- Convierte cualquier programa en un **servicio de Windows**, lo vigila y lo vuelve a arrancar si se
  cae, con una espera que crece si se cae en bucle (de 2 s a 256 s); pausar el servicio cancela la
  espera.
- **Icono junto al reloj** con todos tus servicios y su estado (punto verde, gris, ámbar o rojo):
  arrancar, parar, pausar, reiniciar, editar, abrir su salida y darlos de baja sin abrir nada más.
  Avisa si un servicio se para sin que nadie lo pida.
- **Editor por pestañas** con todas las opciones: cuenta (con el derecho de iniciar sesión como
  servicio), dependencias, prioridad y procesadores, parada escalonada (Ctrl+C, cerrar ventanas,
  terminar) y del árbol de procesos, qué hacer al salir según el código, ficheros de salida con hora
  en cada línea y rotación, entorno y ganchos.
- **Importa los servicios de otro gestor de servicios** conservando su configuración, a mano o
  **automáticamente** (una tarea programada al arrancar el equipo y cada 15 minutos), y se puede
  deshacer.
- **Línea de órdenes** para scripts con las órdenes de siempre (`install`, `set`, `get`, `start`,
  `dump`, `import --all`, `auto-import`…).
- Sin nada privilegiado escuchando: cada cambio pide permiso de administrador en ese momento, o se
  abre una ventana de administrador para varios cambios seguidos.
- Visor de eventos (origen sOCWSManager), español e inglés, tema claro y oscuro, guía de
  configuración y novedades.
- Por dentro: especificación y arquitectura escritas antes del código (SDD), 288 pruebas automáticas
  (90,4 % de la lógica) y 8 de interfaz.

**English**

- Turns any program into a **Windows service**, watches it and starts it again if it crashes,
  waiting longer if it crashes in a loop (from 2 s up to 256 s); pausing the service cancels the wait.
- **Icon next to the clock** with all your services and their state (green, grey, amber or red dot):
  start, stop, pause, restart, edit, open their output and remove them without opening anything
  else. It warns you if a service stops without being asked to.
- **Tabbed editor** with every option: account (with the log on as a service right), dependencies,
  priority and processors, staged stop (Ctrl+C, close windows, end) of the whole process tree, what
  to do on exit by exit code, output files with a timestamp on each line and rotation, environment
  and hooks.
- **Imports the services of another service manager** keeping their settings, by hand or
  **automatically** (a scheduled task at startup and every 15 minutes), and it can be undone.
- **Command line** for scripts with the usual commands (`install`, `set`, `get`, `start`, `dump`,
  `import --all`, `auto-import`…).
- Nothing privileged left listening: each change asks for administrator permission at that moment,
  or an administrator window can be opened for several changes in a row.
- Event Viewer (source sOCWSManager), Spanish and English, light and dark theme, setup guide and
  what's new.
- Under the hood: specification and architecture written before the code (SDD), 288 automated tests
  (90.4 % of the logic) and 8 UI tests.
