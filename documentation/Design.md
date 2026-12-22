# Design Rules

These rules keep AI Studio calm, consistent, and easy to learn: the same thing looks and behaves the same everywhere, and every color, size, and icon means one thing. They collect the decisions made during the redesign of the chat page, together with what the established design systems agree on; see "Sources". They bind everyone who changes what users see, people and coding agents alike.

Every rule has an ID, such as C3. Cite it in plans, reviews, pull requests, and code comments. A rule never changes its ID; a rule which is dropped or replaced keeps its ID, marked "Dropped" or "Replaced by <ID>", so that older references still lead somewhere.

## The Aim

AI Studio works for everyone from the first minute, also for someone who has never used an AI before, and makes them want to stay. A user first gets something which works; the app teaches what else is there afterwards, while they use it.

- **It works right away**, with as little setup as possible.
- **Nothing overwhelms.** A user never faces a pile of choices, windows, or tasks which they do not understand yet.
- **Exploring reveals more.** Advanced functions show themselves step by step, where the user looks for them.
- **It feels familiar.** What users know from other apps works the same way here.
- **Nobody wonders what to do now.** Every view shows its next step.

Every rule below serves this aim. Consistency, calm, and the scales exist so that each thing has to be learned only once. When a rule and the aim pull apart, the aim wins: change the rule, with its reason.

## How These Rules Work

**Scope.** The rules on placement, color, icons, navigation, feedback, and wording apply to the whole app. The scales of text and control sizes (T, S) apply to the chat view and to everything which opens over it; the rest of the app keeps MudBlazor's sizes until it is redesigned. Text which a model wrote, such as the headings and tables of an answer, is content: it follows the Markdown renderer, not these scales.

**Before you build.** Read this document. Your plan names, for each new or changed element, where it goes (D, A) and which color, text size, control size, and icon it takes, each taken from the registry entry of the element most like it. Four kinds of change are visual decisions, which the developer makes on a drawing before anything is built:

- a new element in the main view, rather than behind hover, in a menu, or in the details (D1);
- a new meaning for a color, or a color for a new state (C2);
- a size which the registry does not hold yet (T2, S8);
- a new meaning for an icon (I2).

**When a rule is in the way.** Never break a rule silently, and never fall back on a pattern of older code instead. Stop and ask the developer: name the rule, say why it is in the way, and first offer the closest solution which keeps it. The answer leads to one of three outcomes:

1. The change adapts and keeps the rule.
2. The rule does not fit in general: change or replace it, see "Changing a rule".
3. The case is a true exception: build it, put the comment `Design exception <ID>: <reason>` at the code, right above the place, and add a line to "Exceptions" with the file, the reason, and the date. The comment covers the lines from where it starts to the next comment of its file.

An exception with only one of its two entries counts as a violation. A rule which keeps collecting exceptions gets reconsidered, not stretched.

**Changing a rule.** The rules are not set in stone: anyone may change or replace one, with a reason which a later developer can follow. Write the new wording in place of the old one and keep the ID; a rule which now says something else entirely gets a new ID, and the old one stays, marked "Replaced by <ID>". Add a line to "Rule History" with the date, the rule, what changed, and why. A change without a reason does not pass review. An agent changes a rule only after the developer agreed.

**After you build.** Go through "Before You Hand Over". Add every size, color, and icon which the change uses for a new kind of element to the registry, so that the next feature can compare. The description of the pull request gets a section "Design": the rules the change breaks, with their reasons; the registry entries it adds; and screenshots of each of its states in light and dark mode. Write "none" for a change which nobody sees.

**Checked by a test.** `DesignRulesTests` in `app/Tests/Design/` checks what a machine can check in the chat view: the text sizes (T1), alerts (F2), spinners and progress bars (I8), justified text (W7), the `title` attribute (W8), the colors of buttons (C7), and colors which are not named (C8). It also checks that every exception has both of its entries. Places which broke a rule before the test existed are listed in it, with their count. That list only shrinks: never add a place to it.

**Older code.** Much of the app predates these rules. Never copy a pattern from older code; take the one this document names. A change which touches a place that breaks a rule does not extend the break and names it in the pull request; the fix is a change of its own.

**Merges from main.** A feature which arrives with a merge is checked against these rules as well. Whatever breaks them goes into the notes of the branch and is fixed in a change of its own, never inside the merge.

## Principles

- **P1 Minimal by default, richer on exploration.** The main view shows what most people need for the task at hand. More reveals itself where the user looks for it: on hover or focus, in a menu, in the details. Nothing is removed for the sake of calm; it is restructured.
- **P2 Every element earns its place.** Before something new enters the main view, it passes the placement test (D1) and the whole-window check (D7). Missing information hurts as much as clutter does: the test asks where an element belongs, not whether it may exist.
- **P3 The content comes first.** The chat view exists for what the user and the model write. Frames, labels, and controls stay quiet around it.
- **P4 One mechanism per concern.** Before adding a component, a style, or a pattern, find the one which already does the job and reuse it. Two ways of showing the same kind of thing drift apart, and users have to learn both.
- **P5 One fact, one place.** A fact shows once, where it is acted upon. A fact told in four places in four colors reads as four problems.
- **P6 The same everywhere.** The same action takes the same icon, the same words, and the same behavior wherever it appears, and a component behaves the same in every place it is used.
- **P7 Nothing jumps.** Content only grows at its end, expanding keeps the reading position, controls keep their place in every state and setting, and hovering never shifts a layout.
- **P8 Nothing important disappears.** Whatever the user may need later, such as why an answer stopped, stays where it happened and is stored with it. A snackbar or a popup is never the only record.
- **P9 A beginner understands it.** Every control and every state explains itself to someone who uses AI Studio for the first time, through its words, its icon, or its tooltip, without a manual.
- **P10 Draw first, build as drawn.** A visible change is drawn and agreed before it is built, and the build matches the drawing in icon, color, size, and behavior. A change meant to be visual only never changes behavior.
- **P11 It works right away.** Every setting has a default which works, so a new feature runs without being set up first. The app asks only for what it cannot know, such as a provider and its key, and only at the moment it is needed, never as a hurdle before the first result.
- **P12 Few choices at a time.** A view or a dialog offers only the choices needed now, with a sensible one preselected. Advanced options wait behind "More settings" or in the settings window (G). Never ask a user to decide something they cannot understand yet; decide it for them with a default which they can change later.
- **P13 Familiar from other apps.** Where users know a concept from other apps, such as the list of chats on the left, the message field at the bottom, Enter to send, ⋯ for more, a trash can to delete, or Ctrl+F to find, AI Studio uses the same concept, word, and icon (I3). A concept of its own comes only where no known one fits, and it then explains itself (P9).
- **P14 Always a next step.** An empty view says what belongs there and offers the first step. A blocked action says why and how to get past it (D6), and an error says what helps (F10). Nothing ends in a dead end.

## Placement: Where Something New Goes

- **D1 The placement test.** Ask these questions in order and take the first answer which works:
  1. Can it be left out? A control or a text which only states what another control already implies, or which has nothing behind it, stays out.
  2. Can an existing element carry it? Change an icon, a status word, or the color of an icon (C2) instead of adding an element.
  3. Can it wait until the user looks for it? Show it on hover and focus, in a tooltip, in the ⋯ menu, or in the details.
  4. Must it be seen without looking for it? Then it becomes a small mark beside the element it concerns, with a tooltip which explains it.
  5. Only when none of these works does it become a new visible element, as a visual decision on a drawing of the whole window (D7).
- **D2 Placement by kind.**

| Kind | First choice | Then | Never |
|---|---|---|---|
| Information about a state | Nothing, when the state is what the user expects (D5) | A changed icon or status word; a small mark with a tooltip; a step row, when it must stay with an answer | An alert, a card, or a paragraph in the chat view |
| An action | Visible, when it is the main action of its place or used all the time | On hover and focus of its row; in the ⋯ menu | Reachable only on hover, without a menu or a keyboard route |
| An explanation | None, when the control explains itself | A tooltip; a `HelpTooltip` (?) beside the control; in the settings, help which unfolds below its field | A block of text above or below the content |
| A setting | Its home in the settings window (G1) | Where it changes the work at hand: the same component, with a way to its home | A second copy with logic of its own |

- **D3 The model case.** A new answer in another chat shows as a dot on the icon of that chat, and a collapsed workspace which holds one shows the dot on its folder. No banner and no line of text announces it.
- **D4 Hover reveals, and so does the keyboard.** Whatever hover shows also shows on keyboard focus and stays reachable through a menu or a keyboard route. Hover reveals secondary and repeated actions only, never the only way to the main action of a place, and never information the user needs to avoid a loss. Hover feedback shows at once; content which opens on hover waits about 0.3 seconds and stays about 0.3 seconds after the pointer leaves, as `CompactMenu` does. A control hidden until hover stays transparent rather than removed when removing it would make the layout jump.
- **D5 Success is silent.** What went as expected shows nothing extra: no check for a step which worked, no snackbar for a routine save. A brief sign right after the user's own action, such as the check of Copied, is fine.
- **D6 Hide rather than gray.** Grayed controls add noise and puzzle beginners, so gray stays the exception.
  - What does not apply because a precondition is missing stays out until it applies, such as a setting which only matters while another one is on, or the entries for workspaces while workspaces are switched off.
  - Gray only where seeing the option matters, always with its reason on hover:
    - the organization decided it: the setting shows its value with a lock, so that the user sees the decision was made for them;
    - another choice of the user blocks it, and seeing it tells how to get it, such as a data source which the chosen provider may not receive;
    - it waits for a moment in a fixed row, where hiding it would make the row jump (P7).
  - Nothing locks without saying why.
- **D7 The whole window.** A new visible element is judged on a drawing of the whole window, in its busiest realistic state and in an empty chat, in light and in dark mode, never on the element alone. When the window no longer looks calm, trim or move things until it does.
- **D8 Watch the places which grow.** The composer, the author line of an answer, and the rows of the chat list gain something with almost every feature. A new element there needs a reason why it cannot live in a menu or in the details.

## Anatomy Of The Chat View

Each part of the chat view holds one kind of thing. A new piece goes into the part which holds its kind; when no part fits, that is a visual decision.

- **A1 The page.** One header bar spans the chat list and the chat. It looks the same whether the list shows or not, so its buttons never move: at its start the list toggle and New chat, in its middle the path of the open chat ("place / name", both parts links), at its end the search field and the settings of the chat. Below it stand the chat list at the left and the chat at the right; the composer closes the chat at its bottom. In a window too narrow for both, the list floats over the chat.
- **A2 A prompt.** A tinted bubble at the right, its attachments above it, no header. Its actions stand right-aligned below it, the time first.
- **A3 An answer, from top to bottom.**
  1. **Author line:** the logo of the provider, the name of the model, and the tools label which names the tools the answer could use. It says who answered and with what.
  2. **Response:** the steps and the text, in the order they happened: thinking, tool calls, text, and the lines which say why an answer stopped early or failed. New steps only ever join at the end.
  3. **Sources:** what the answer drew on.
  4. **Action row:** the frequent actions as free icons (copy, edit, regenerate, show less), the ⋯ menu with everything else (export, send to, details, continue from here, remove), and the time. It appears once the answer is complete.

  Nothing stands below the action row.
- **A4 Where a new piece of an answer goes.**

| The piece is … | It goes … |
|---|---|
| A state of one step, such as waiting, allowed, declined, or failed | Into the row of that step, as its icon or as a small mark with a tooltip |
| A question the answer waits for, such as a confirmation | Into the row of the step which waits; its choices stay with that row |
| A state of the whole answer, such as stopped early or failed | Into a step row of its own, where it happened |
| A fact about the answer, such as the model, the system prompt, the tokens, or the time it took | Into the details, in the ⋯ menu |
| Something the answer drew on | Into the sources |
| An action which users take on most answers | Into the action row, as a visual decision |
| Any other action on an answer | Into the ⋯ menu |

- **A5 The composer.** The message field and one row of controls below it. A state of the composer, such as a transcription which still runs, shows as a chip or a mark in that row, never as an alert.
- **A6 A row of the chat list.** Its icon names the item and carries its state (C2, I4); its name stays in the text color, on one line, and ends with an ellipsis. Buttons which act on the row show on hover, on keyboard focus, for the open chat, and while their menu is open.
- **A7 Assistants.** Assistants keep their card layout and MudBlazor's sizes until they are redesigned; the rules on color, icons, feedback, and wording apply to them already.

## Color

- **C1 Color carries meaning, never decoration.** Each color below means one thing in the whole app. A color is chosen for what it says, never for how it looks; when no meaning fits, the element stays neutral.
- **C2 The meanings.**

| Role | Token | Means | Examples | Never |
|---|---|---|---|---|
| Accent | `Color.Primary`, the purple of the app | What is current: where the user is, the main action at hand, and what waits for the user to act | The open chat, the shown row of a panel, Send, a filled Run, links such as Show more, a step which waits for the user's decision | A state which went wrong; decoration |
| Info | `Color.Info`, blue | Something worth knowing which asks for nothing: what is new since the user last looked, or a notice on a page or in a dialog | An unread answer; the dot of a collapsed workspace which holds one; an info alert on a settings page | Buttons, locks, progress, decoration |
| Warning | `Color.Warning`, orange | Something went or may go wrong, while nothing failed for good: done but maybe faulty, or a risk ahead | An answer which stopped at its limit of output tokens; an answer which came although one of its steps failed; a file read only in part; a context window which is nearly full | A question as such (C3); anything the user does or decides, such as a confirmation, a choice, or a cancellation; work going on; a button |
| Error | `Color.Error`, red | Did not work at all, or ends or destroys something for good | A failed answer; a step which failed; Delete, Remove, and Stop, which ends an answer before it is complete; the confirming button of a question whose answer loses something | A warning made louder; a decision which loses nothing, such as Decline or Cancel; a lock |
| Found, default | `--chat-search-sign`, amber; the yellows of the search as backgrounds | Found by the search; the default among choices | The magnifier of a found chat, the highlight of a hit, the star of a default | Text; warnings |
| Trust | The colors of `ConfidenceLevel` | How far a provider is trusted, or what a chat requires | The handshake of the provider, the seal of a protected chat | Anything but trust; a trust color without its icon |
| Neutral | The text colors, `--mud-palette-action-default` | Everything without a state of its own, and work going on, which pulses | Times, captions, the pulsing hourglass, a step which the user declined, the safe way out of a question such as Decline or Cancel | — |

  `Color.Success` marks no state, since success is silent (D5); it appears only as the brief sign after the user's own action, such as Copied. `Color.Secondary` and `Color.Tertiary` carry no meaning and stay unused.
- **C3 A question is not a warning, and what the user does is never orange.** Asking the user to decide, confirm, or choose is neutral: the question stands in the text color, and its buttons take the accent, red by C2, or no color. Only a question about a risk ahead may show the warning sign, beside the risk it names, such as a context window which is nearly full; its buttons still never take orange. Orange says that something went or may go wrong, never that the user is asked.
- **C4 Each mark describes what it sits on.** Did it not work at all, or is something lost for good? Then it is an error. Did it work, but may be faulty, or may something go wrong ahead? Then it is a warning. A step which failed is therefore an error in its own row, while the answer it belongs to is a warning when it still came, shown where the answer is marked as a whole, such as the chat list; one fact, so no second line inside the answer (P5). A condition which keeps an action from starting is neither, and gets no warning sign: what cannot be used is grayed with its reason (D6), since the user cannot run into the problem anyway. A provider which the chat does not trust enough is grayed in the provider menu, with the reason on hover, so it cannot be chosen; where one is selected all the same, such as after a text with stricter requirements was sent into the chat, Send waits and says why.

| Case | Color | Shown as |
|---|---|---|
| The answer stopped at its limit of output tokens | Warning | A step row "Incomplete: …" with the triangle |
| A step of the answer failed, and the answer came | Error for the step, warning for the answer | The status in the row of the step; the mark of the chat in the list |
| The answer failed, and nothing came | Error | A step row with the error icon |
| The user declined a step | Neutral | The decline icon in the row of the step |
| A step waits for the user's decision | Accent | A shape of its own, in the row of the step and in the chat list |
| Work goes on | Neutral, pulsing | The hourglass in the list, the icon of the step in the answer |
| An answer is new | Info | The bubble with a dot |
| A risk ahead, such as a context window which is nearly full | Warning | The sign beside what it concerns |

- **C5 Text stays in the text color.** Names, messages, descriptions, and questions are written in the text color or the secondary text color. A state colors its icon, a dot, a frame, or one short status word. On white, red reaches about 3.4:1 and orange and green about 2.2:1, where text needs 4.5:1. An alert colors its text by itself, one more reason it stays out of the chat view (F2).
- **C6 Color never stands alone.** Every state also differs by its shape or by its words, so that it reads without color and for people who see colors differently: a failed answer shows a bubble with "!", a warning a triangle, work going on an hourglass.
- **C7 Buttons.** The main action of a view takes the accent, filled, at most one per view. A button which ends or destroys something for good is red (C2). Every other button is neutral, as text or outlined in the default color. The safe way out of a question, such as Decline, Cancel, or Keep, is always neutral, also beside a red button, since it loses nothing. No button is orange, blue (`Info`), green, or in `Secondary` or `Tertiary`.
- **C8 Only named colors.** Every color comes from MudBlazor's palette (`Color.*`, `--mud-palette-*`) or from a variable of `app.css` which has a value for light and for dark mode. A component never hard-codes a color, such as `lightgrey` or a hex value; a new variable goes into `app.css`, with a comment saying what it means.
- **C9 A group shows its most urgent state.** Where one mark stands for several items, such as the dot of a collapsed workspace, it shows the state which needs the user most: waits for the user, then failed, then a warning, then something new.
- **C10 Lines.** Framed areas of the chat page take `--mud-palette-lines-inputs`, the line of the composer at rest; lines inside a frame take `--mud-palette-lines-default`. A field in focus shows 2 px in the accent.
- **C11 Contrast.** Text reaches 4.5:1 against its background, icons and the lines of controls 3:1, in light and in dark mode. The amber sign of the search is a recorded exception.
- **C12 Light and dark.** Every color, tint, and line is checked in both modes before handing over.

## Text

- **T1 Four sizes.** The chat view uses four steps of MudBlazor's typography, each with a role:

| Size | Typo | Role |
|---|---|---|
| 20 px | `h6` | The title of a dialog or a panel |
| 16 px | `body1` | Content and what names it: messages, names in lists, entries of menus, the steps of an answer |
| 14 px | `body2` | What surrounds the content: details, labels, links such as Show more, code, headings of menus |
| 12 px | `caption` | Meta information: times, counts, badges, hints, tooltips |

  `Typo.button`, 14 px with weight 500 in capitals, titles the sections of the chat list and nothing else.
- **T2 Compare before choosing.** A new text takes the size of the registry entry most like it in role. A text which fits no role, or a size outside the four, is a visual decision.
- **T3 Neighbors differ by one step.** Texts which stand together, such as a name and its label or a row and its details, differ by one step of 2 px: 16 beside 14, 14 beside 12, never 16 beside 12. Only a title stands further above its content.
- **T4 Hierarchy through size, weight, and the secondary color.** Weights are 400 and 500. Never mark a state or a hierarchy with bold, italics, underlines, or capitals, apart from the section titles of T1 and links, which underline on hover. Bold and italics belong to what the user or a model wrote.
- **T5 Sizes from variables.** In CSS, a text size comes from MudBlazor's variables, such as `var(--mud-typography-body2-size)`, never as a literal. This document gives pixels at a scale of 100 %.
- **T6 Register every use.** The text of a new kind of element goes into the registry, with its size, its role, and its component.

## Sizes, Spacing, And Shapes

- **S1 Control heights.** Buttons of the chat view take one of three heights: `--button-height-bar` (40 px) for the free icons of the header bar, `--button-height-row` (32 px) for the buttons of a row, such as the actions of a message or the composer, and `--button-height-inside` (24 px) for a button inside another control. The padding follows from the height: `calc((height - icon) / 2)`. MudBlazor's `Size.Small` (26 px) and its default (36 px) match none of them and stay out of the chat view.
- **S2 Rows.** A row of a list is 40 px tall, as in the chat list; the header bar is 48 px.
- **S3 Icon sizes.** An icon which names an item, such as a chat or a folder, is 24 px; one which acts on an item or marks it takes `--icon-size-compact`, 20 px. The same icon has the same size in a row and in its menu. An icon in a pill is a step smaller and takes the class `pill-icons`.
- **S4 Radii.** Controls and highlights take the theme's 4 px, panels and popovers 8 px; a pill is fully round, the prompt bubble 16 px. A radius changes for the whole app or not at all.
- **S5 Space.** No large empty areas; a hidden control which never shows takes no space. Icons in one column align, also beside a scrollbar (`scrollbar-gutter: stable`).
- **S6 One scrollbar per area.** Headers and the first fixed entries stay put; only the list below them scrolls. A dialog is sized so that it needs no scrolling in a window of usual size.
- **S7 Long names.** Names and titles stay on one line and end with an ellipsis. Layouts fit the longest German text, such as the section title "Selbstlöschende Chats".
- **S8 Register every new size.** Heights, widths, and icon sizes of a new kind of element go into the registry; a size it does not hold yet is a visual decision.

## Icons

- **I1 Only from `AppIcons`.** Components never pick a Lucide or MudBlazor icon themselves; MWAIS0017 refuses it.
- **I2 One meaning, one icon.** A constant is named after its meaning, not its shape. The same action takes the same icon everywhere, and two actions never share one in the same place. A new meaning gets a constant of its own, even when it shares the shape of another one.
- **I3 Familiar first.** Prefer the icon users know from other apps for the same action: a trash can deletes, a square copies, a split continues in a copy.
- **I4 States are data.** The states of an item form an enum mapped to icons and colors, as in `ChatIndicator`. A new state adds an entry with its icon and color, takes the same slot and size, and gets a test.
- **I5 Uneven glyphs.** A glyph which looks too large or too small beside its neighbors is replaced by an icon drawn on the grid, never corrected with a size of its own.
- **I6 Outlined, and all or none.** Icons are outlined. In a group, such as the entries of a menu, every entry has an icon or none does.
- **I7 Little weight where it repeats.** An icon shown on every row stays light. Size shows importance, so what names an item stands above what acts on it.
- **I8 One motion.** Work going on pulses with `status-pulse` of `app.css`: the same motion and rhythm everywhere, all in step. The chat view shows no spinner and no progress bar. With reduced motion nothing pulses, and the icon or the text still says that work goes on.

## Navigation: Menus, Windows, And Clicks

- **N1 Short ways for daily work.** What users do every day, such as starting or switching a chat, sending, copying, or exporting an answer, takes at most three clicks from where it starts, and every click shows where it leads. Rare setup work, such as adding a provider, a data source, or a template, may take longer, but never through stacked windows (N3). Counting clicks alone says little; N2 and N3 keep the ways short and clear.
- **N2 At most one submenu.** A menu may open one submenu, never a third menu from there. When a choice needs more, such as the templates of a format, it becomes a group with a heading inside the submenu, or a dialog.
- **N3 One window at a time.** At most one menu, popover, or dialog is open. A dialog never opens another dialog, apart from a question which confirms the step just taken and the file dialog of the system.
- **N4 Menus.**
  - An entry which does not apply stays out; one which has to wait, or which another choice blocks, is grayed and says why (D6). A menu without entries stays out, with no ⋯ or ▾.
  - Frequent entries come first; an entry which destroys something comes last, after a divider, with its icon in red.
  - A heading explains an order, never a color; a check marks the chosen entry.
  - Two menus for the same thing, such as the ▾ beside the name of a chat and the ⋯ of its row in the list, offer the same entries in the same order.
  - A menu filled from data gets `MaxHeight="@MenuDefaults.MAX_HEIGHT"`, every entry of a `CompactMenu` is a `CompactMenuItem`, and the menus of the chat list open to the right.
- **N5 One control, one behavior.** A click does one thing, and hover and click on the same control show the same content. Only what a click acts on highlights.
- **N6 A link is a link.** What looks like a link takes the user somewhere; what does something looks like a button.
- **N7 Back returns to the origin.** Going deeper shows the new page from its top; going back returns to the element the user came from, with the focus on it.
- **N8 Local and general.** What the chat window shows concerns this chat. A setting for all chats opens in the settings window at its place, never inline in a chat.
- **N9 A way out.** Every overlay closes by its close button and by Escape, a popover also by a click beside it.

## Feedback And States

- **F1 Where feedback goes.**

| Kind | Place |
|---|---|
| The state of an item | At the item, as its icon or a mark, stored with it |
| The state of a step of an answer | In the row of that step |
| Something the user may need later | In place, never only in a snackbar |
| A short confirmation of the user's own action, needed no longer than a moment | A brief change of the control, such as the check of Copied, or a snackbar |
| A decision needed now, before anything goes on | A dialog with a question |

- **F2 No alert in the chat view.** `MudAlert` belongs to pages and dialogs, one per view at most. In the chat view, a state of an answer is a step row and a state of the composer a chip.
- **F3 Every state of an answer is a step row.** Thinking, a running tool, writing, waiting for the user, stopped early, and failed are rows of `AnswerStepRow`, in the order they happened, with their icons in one column. They are stored with the answer, and they look the same with or without tools and with or without text before them.
- **F4 A step shows once.** Its row carries its whole story: running, waiting for the user, allowed, declined, failed. A step which waits says that it waits, never that it runs.
- **F5 Work going on pulses in gray.** It takes no color of its own (C2).
- **F6 Only the blocked action waits.** When something cannot happen, only that action grays and says why; the user can still type, edit, and change what applies from the next message. Nothing stays locked longer than it must.
- **F7 A warning leaves with its cause.** It disappears as soon as its cause is gone.
- **F8 Confirmations are rare.** Ask only before a loss which cannot be undone, and prefer undo where it is possible. The question names what is lost, and its buttons name the outcomes, such as "Delete and continue" rather than "Yes". The confirming button is red when it loses something and takes the accent otherwise (`ConfirmDialog.IsDestructive`).
- **F9 No automatic scrolling.** A streaming answer never scrolls the chat, and expanding keeps the reading position.
- **F10 An error says what happened and what helps.** Plain words, the specific problem, and a remedy when there is one; never only a code, and never blame.

## Wording

- **W1 Short and neutral.** A help text describes what something does, in one or two sentences with one idea each, without naming buttons, panels, or the layout.
- **W2 Descriptions without "you" or "we".** They describe the behavior, in the passive where that reads naturally, and use `T()`, not `TA()`. Buttons and menu entries are verbs, such as "Delete chat".
- **W3 The same word for the same thing.** Providers are trusted, chats are protected; chats, workspaces, data sources, tools, prompts, and answers keep their names everywhere.
- **W4 Say it once.** A title and the sentence below it never start alike, and a tooltip never repeats the visible label. The tooltip of an icon button starts with a verb and stays below about 75 characters.
- **W5 An ellipsis promises a question.** A label ending in "..." asks before it acts or asks for more input, such as "Continue from here...".
- **W6 Name what is hidden.** A disclosure names its contents, never "Advanced"; fields drop "(Optional)".
- **W7 Left-aligned in the chat view.** Justified text leaves gaps in narrow cards and short lines.
- **W8 Tooltips through `MudTooltip` only**, never the `title` attribute of the browser. The tooltip of a button which opens something sets `ShowOnFocus="@false"`.
- **W9 Status texts.** An ongoing state ends with an ellipsis, such as "Thinking..." or "Writing...". A finished one says what happened, such as "Thought for {0}" or "Incomplete: …".

## Accessibility

- **X1 Keyboard.** Everything reachable by pointer is reachable by keyboard. What hover reveals also shows on keyboard focus (`:focus-visible`), and the focus is always visible.
- **X2 Names.** An icon button carries an `aria-label` equal to its tooltip; menus and panels state their role and whether they are open.
- **X3 Targets.** A clickable target is at least 24 × 24 px.
- **X4 Tooltips** stay while the pointer rests on them and close with Escape, and they never hold the only copy of something the user needs.
- **X5 Motion** follows the reduced motion of the system (I8).
- **X6 Touch and pen** open by a tap what hover opens for a mouse.

## Settings

- **G1 One home per setting**, in the settings window.
- **G2 General or per case.** A general setting never varies per chat; a choice which varies per chat or per run belongs to the chat or the run.
- **G3 Essentials first.** What most people need shows first. The rest waits behind one "More settings" bar whose subtext names what it holds, at most two levels deep.
- **G4 A field whose value applies never hides** behind "More settings". A changed value marks itself and offers a reset.
- **G5 Dropdowns for choices** among several options, rather than segmented controls or groups of radio buttons.
- **G6 Optional choices** offer "Default (X)" and "Not set".
- **G7 Managed settings** show their lock.

## Before You Hand Over

1. Does every new element pass the placement test (D1), and does the whole window still look calm (D7)?
2. Does every piece sit in the part of the anatomy which holds its kind (A4)?
3. Does every color follow its meaning (C2), with nothing the user does in orange (C3), text in the text color (C5), and a shape beside every color (C6)?
4. Do all sizes come from the registry, and are the new ones registered (T, S)?
5. Does every icon come from `AppIcons` with the right meaning (I)?
6. At most one submenu, one window at a time, daily work within three clicks (N)?
7. Do states show where they happen, stored, without an alert in the chat view, with every step once (F)? Is gray used only where D6 allows it?
8. Are the texts short, neutral, left-aligned, and passed through `T()` (W)?
9. Keyboard, focus, reduced motion, and both color modes checked (X, C12)?
10. Is every broken rule agreed, commented at the code, and listed under "Exceptions", every changed rule listed under "Rule History" with its reason, and does the pull request have its section "Design"? Does `DesignRulesTests` pass?
11. Does a beginner get a working result without setting anything up, with few choices at a time, familiar concepts, and a next step in every state (P11 to P14)?

## Registry

What the app uses, per kind of element. Before choosing a size or a color for something new, find the entry most like it here; after building, add the new kind.

### Text Sizes

| Size | Element | Component |
|---|---|---|
| 20 px, `h6` | Titles of dialogs | Every dialog |
| 20 px, `h6` | Title of the tools and data panel | `ToolsAndDataPanel` |
| 16 px, `body1` | Text of prompts and answers | `ContentBlockComponent` |
| 16 px, `body1` | Name of the model in the author line, weight 500 | `ContentBlockComponent` |
| 16 px, `body1` | Path of the open chat in the header bar, both parts | `ChatComponent` |
| 16 px, `body1` | Names of chats and workspaces in the list; "No chats found" in the secondary color | `Workspaces` |
| 16 px, `body1` | Entries of compact menus | `CompactMenu`, `app.css` |
| 16 px, `body1` | Step rows of an answer: "Thinking...", "Thought for …", tool calls, "Writing...", "Incomplete: …" | `AnswerStepRow`, `ContentBlockComponent` |
| 16 px, `body1` | Rows of the tools and data panel | `ToolsAndDataPanel` |
| 16 px, `body1` | Entries of the sources | `SourcesList` |
| 14 px, `body2` | Tools label in the author line | `ContentBlockComponent` |
| 14 px, `body2` | Show more and Show less, in the accent, underlined on hover | `ContentBlockComponent` |
| 14 px, `body2` | Details of a step: titles with weight 500, arguments, and results | `ContentBlockComponent` |
| 14 px, `body2` | The details card of a message | `ContentBlockComponent` |
| 14 px, `body2` | Code in the chat, inline and in blocks | `ContentBlockComponent` |
| 14 px, `body2` | Headings in menus, such as "Current workspace" | `NewChatButton` |
| 14 px, `body2` | "Show all chats" during a search | `Workspaces` |
| 14 px, `button` | Section titles of the chat list, weight 500, capitals | `Workspaces` |
| 14 px, `body2` | Summary and the reason of an unavailable entry in the tools and data panel | `ToolsAndDataPanel` |
| 14 px, `body2` | Text of a help card | `HelpTooltip` |
| 12 px, `caption` | Time of a message | `ContentBlockComponent` |
| 12 px, `caption` | Language of a code block | `app.css` |
| 12 px, `caption` | Group headings and hints of the tools and data panel | `ToolsAndDataPanel` |
| 12 px, `caption` | Count of hits of a collapsed workspace during a search, weight 500 | `Workspaces` |
| 12 px, `caption` | Tooltips, weight 500 | MudBlazor |
| 12 px, `caption` | Reminder below the message field | `HalluzinationReminder` |
| 12 px, `caption` | Label of a framed list | `FramedList` |

### Icon Sizes

| Size | Element |
|---|---|
| 28 px in a 32 px box | Logo of the provider in the author line |
| 24 px | Icons which name an item: chats and folders in the list; the free icons of the header bar |
| 20 px, `--icon-size-compact` | Icons which act on an item or mark it: the buttons of list rows, the action row of a message, entries of compact menus |
| 20 px, `pill-icons` | Icons of the New chat pill |
| 18 px | Icons of step rows |
| 16 px, `pill-icons` | Icon of the tools label |
| 16 px | Icons of `icon-button-compact`, in the sources and the file actions |
| 14 px | Icons of the tree in the details of a step |
| 8 px | The dot of an unsaved chat |

### Heights And Widths

| Size | Element |
|---|---|
| 48 px | Header bar, at least |
| 40 px | Free buttons of the header bar; rows of lists: the chat list, its section titles, the tools and data panel |
| 32 px | Buttons of a row: actions of a message, buttons of list rows, the composer; the action row of a message; the New chat pill; the header of a code block |
| 28 px | Step rows of an answer, at least |
| 24 px | Buttons inside a control: those of a code block, the ▾ beside a name, the arrows of the search; the tools label |
| 56 px | Header of the tools and data panel, at least |
| 37rem | Least width of the chat |
| 17.5rem to 32rem, 18rem by default | Chat list, with 1rem of space to the chat |
| min(46rem, 90vw) × min(32rem, 70vh) | Tools and data panel, with a list column of 15.5rem |
| 75 % at most | Prompt bubble |
| 60 px | Indent of the text of an answer below its author line |
| 6rem, about four lines | Height of a clamped message, clamped only when at least two more lines hide |
| 240 px at most, then scrolls | Details of a step |
| 260 to 380 px | Details card of a message |
| 20rem at most | Menu of places of New chat |
| 240 to 380 px | Search field |

### Colors Of States

| State | Color | Shape | Where |
|---|---|---|---|
| The open chat | Accent, a tint of 10 % | The tint of the row | Chat list; the shown row of the tools and data panel |
| The chosen entry | — | A check | Menus |
| Work going on | Neutral, pulsing | The hourglass; in an answer the icon of the step | Chat list, answer |
| An unread answer | Info | A bubble with a dot; a folder with a dot | Chat list |
| Waits for the user | Accent | To be drawn | Chat list, workspace, navigation, row of the step |
| Stopped early; came although a step failed | Warning | The triangle | Step row, chat list |
| Failed | Error | A bubble with "!"; in an answer the error icon | Chat list, step row |
| A step failed | Error | Its status in the row | Row of the step |
| Found by the search | Amber sign, yellow highlight | The magnifier | Chat list, messages |
| Trust | The trust colors | Handshake, seal | Provider, chat |
| A destructive entry | Error | Its icon | Last entry of a menu |
| Token count near full, exceeded | Warning, error | The count | Below the message field |

## Exceptions

Every agreed break of a rule. Each has two entries: the comment `Design exception <ID>: <reason>` at the code, and a line here which names its file. `DesignRulesTests` checks that both exist.

| Rule | Where | Why | Decided |
|---|---|---|---|
| C11 | The amber sign of the search, `--chat-search-sign` in `app.css` | It reaches 2.0:1 on white, chosen for its look; the shape of the magnifier carries the meaning | Nov 2026 |
| C8 | The tints of the prompt bubble and of its quotes, `ContentBlockComponent.razor.css` | No color of the palette fits; each has a value for light and one for dark mode beside it | Nov 2026 |
| C8 | The trust colors, `ConfidenceLevelExtensions.cs` | The trust levels have a palette of their own, with values for light and dark mode | Before the redesign |
| C8 | The colors of code and its syntax, `app.css` | A code theme is not a state | Before the redesign |

## Rule History

Every change of a rule, with its reason, newest first, so that a later developer understands why a rule reads as it does.

| Date | Rule | Change | Why |
|---|---|---|---|
| 2026-12-22 | The Aim, P11 to P14 | Added | The developer stated the aim behind all rules: a result which works right away, few choices, more on exploration, familiar concepts, and always a next step |
| 2026-12-22 | All | First version | Collected from the decisions of the redesign of the chat page and from the guidelines under "Sources" |

## Sources

The rules above follow these guidelines where they agree, and the decisions of the redesign where they differ.

- **Apple Human Interface Guidelines.** One meaning per color; a red destructive role for buttons; at most one submenu level; one popover, sheet, or alert at a time; disclosure controls for details; controls revealed on hover also reachable another way; tooltips under about 75 characters; alerts only for critical, actionable information; a small set of text styles. [Color](https://developer.apple.com/design/human-interface-guidelines/color), [Buttons](https://developer.apple.com/design/human-interface-guidelines/buttons), [Menus](https://developer.apple.com/design/human-interface-guidelines/menus), [Modality](https://developer.apple.com/design/human-interface-guidelines/modality), [Popovers](https://developer.apple.com/design/human-interface-guidelines/popovers), [Alerts](https://developer.apple.com/design/human-interface-guidelines/alerts), [Disclosure controls](https://developer.apple.com/design/human-interface-guidelines/disclosure-controls), [Pointing devices](https://developer.apple.com/design/human-interface-guidelines/pointing-devices), [Offering help](https://developer.apple.com/design/human-interface-guidelines/offering-help), [Feedback](https://developer.apple.com/design/human-interface-guidelines/feedback), [Typography](https://developer.apple.com/design/human-interface-guidelines/typography), [Generative AI](https://developer.apple.com/design/human-interface-guidelines/generative-ai).
- **Microsoft Fluent 2 and Windows.** Semantic colors only for status, never decoration; an error blocks, a warning does not; warnings are not softened errors; no warning icon on routine questions; no nested dialogs; tooltips hold nothing essential. [Color](https://fluent2.microsoft.design/color), [Message bar](https://fluent2.microsoft.design/components/web/react/core/messagebar/usage), [Dialog](https://fluent2.microsoft.design/components/web/react/core/dialog/usage), [Tooltip](https://fluent2.microsoft.design/components/web/react/core/tooltip/usage), [InfoBar](https://learn.microsoft.com/en-us/windows/apps/design/controls/infobar), [Standard icons](https://learn.microsoft.com/en-us/windows/win32/uxguide/vis-std-icons), [Warning messages](https://learn.microsoft.com/en-us/windows/win32/uxguide/mess-warn), [Error messages](https://learn.microsoft.com/en-us/windows/win32/uxguide/mess-error).
- **Material Design 3.** A small subset of the type scale; the primary color for prominent actions and active states. [Material 3 in Compose](https://developer.android.com/develop/ui/compose/designsystems/material3).
- **IBM Carbon, Atlassian, GitHub Primer, Shopify Polaris.** Status needs at least two of color, shape, and symbol; a group shows its most urgent state; accent colors never carry meaning; text tokens per context; tooltips as a last resort; a badge for the status of one item. [Carbon status indicators](https://carbondesignsystem.com/patterns/status-indicator-pattern/), [Atlassian color](https://atlassian.design/foundations/color), [Atlassian typography](https://atlassian.design/foundations/typography), [Primer color](https://primer.style/foundations/color/overview), [Primer tooltips](https://primer.style/product/components/tooltip/guidelines/), [Polaris banner](https://shopify.dev/docs/api/app-home/latest/web-components/feedback-and-status-indicators/banner.md).
- **Nielsen Norman Group.** The ten usability heuristics; progressive disclosure with at most two levels; the three-click rule is a myth, clear steps count; nothing vital in tooltips; no hover-only signifiers for primary elements; error messages close to their source, in plain words, with a remedy; confirmations only for serious consequences, with buttons named by their outcome. [Heuristics](https://www.nngroup.com/articles/ten-usability-heuristics/), [Progressive disclosure](https://www.nngroup.com/articles/progressive-disclosure/), [Three-click rule](https://www.nngroup.com/articles/3-click-rule/), [Tooltips](https://www.nngroup.com/articles/tooltip-guidelines/), [Contextual menus](https://www.nngroup.com/articles/contextual-menus-guidelines/), [Error messages](https://www.nngroup.com/articles/error-message-guidelines/), [Confirmation dialogs](https://www.nngroup.com/articles/confirmation-dialog/), [Indicators and notifications](https://www.nngroup.com/articles/indicators-validations-notifications/).
- **WCAG 2.2.** Color is never the only signal (1.4.1); contrast of text (1.4.3) and of controls (1.4.11); content on hover or focus (1.4.13); keyboard (2.1.1); targets of 24 px (2.5.8). [Understanding WCAG 2.2](https://www.w3.org/WAI/WCAG22/Understanding/).
- **Interaction with AI.** Make clear what the system does and why; efficient dismissal and correction; a person who can refuse what an AI is about to do, with clear signs while it acts; explanations in response to the user's action, and none when behavior matches expectations. [Microsoft Guidelines for Human-AI Interaction](https://www.microsoft.com/en-us/haxtoolkit/library/), [Google People + AI Guidebook](https://pair.withgoogle.com/chapter/explainability-trust/), [Model Context Protocol, tools](https://modelcontextprotocol.io/specification/2025-06-18/server/tools).
- **Keeping a design system.** Default to the system; ask early; record one-off deviations so they can join the system later; justify every divergence in the change itself. [Brad Frost on governance](https://bradfrost.com/blog/post/a-design-system-governance-process/), [GOV.UK contribution criteria](https://design-system.service.gov.uk/community/contribution-criteria/), [GitLab design contributions](https://docs.gitlab.com/development/contributing/design/).
