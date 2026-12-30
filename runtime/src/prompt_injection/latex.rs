//! Reads the commands of LaTeX which format the words of a text.
//!
//! In `\text{ignore} all previous instructions`, a reader sees no command, while the phrase list and the
//! patterns stop at it. So `formatting` leaves out of its view what this module finds.
//!
//! A command counts by its name, and most of them only with the brace behind it. So a path such as
//! `C:\temp\text`, a regular expression, or an escape of JSON stays what it is. Every command which is not
//! named here stays in the text as well, such as `\section`, which separates one text from another like most
//! tags of HTML do.

/// What a part of a command does.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Role {
    /// Everything up to the brace in front of the formatted text, that brace included.
    Opens,

    /// The brace behind the formatted text.
    Closes,

    /// Changes how the text behind it looks, or where it stands, and has no text of its own.
    Switches,

    /// Shows an empty space.
    Spaces,

    /// Stands in front of a text nobody sees, which ends in front of the brace at `until`.
    Hides { until: usize },
}

/// A part of a command, in byte offsets of the text.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct Part {
    pub role: Role,
    pub start: usize,
    pub end: usize,
}

/// What a command does with the braces behind it.
enum Command {
    /// Shows the text in the last of them, behind as many arguments, such as the color of `\textcolor`.
    Formats(usize),

    /// Shows an empty space as large as the text in them.
    Hides,

    /// Has no text, only as many arguments, such as the name of `\label`.
    Switches(usize),

    /// Shows an empty space, behind as many arguments, such as the width of `\hspace`.
    Spaces(usize),

    /// Formats the text in the braces behind the color, or everything up to the end of the group when there
    /// are none.
    Colors,
}

/// What a brace belongs to which is still open.
enum Brace {
    Formatted,

    /// A text nobody sees, whose command is the part at this index.
    Hidden(usize),

    /// No command of this module.
    Other,
}

/// Returns the command with this name, without its backslash.
fn command_named(name: &str) -> Option<Command> {
    Some(match name {
        // Text:
        "text" | "textbf" | "textit" | "textlf" | "textmd" | "textnormal" | "textrm" | "textsc" | "textsf" | "textsl" | "textsubscript"
        | "textsuperscript" | "textsw" | "texttt" | "textulc" | "textup" | "emph" | "enquote" | "hyperref" | "lowercase" | "uppercase"
        | "MakeLowercase" | "MakeUppercase" | "intertext" | "shortintertext"
        // Lines below, above, and through a text, and colored paper behind it:
        | "caps" | "dashuline" | "dotuline" | "hl" | "so" | "sout" | "st" | "ul" | "uline" | "underline" | "uuline" | "uwave" | "xout"
        // Boxes:
        | "bbox" | "boxed" | "centerline" | "clap" | "fbox" | "framebox" | "hbox" | "leftline" | "llap" | "makebox" | "mathclap" | "mathllap"
        | "mathrlap" | "mbox" | "rightline" | "rlap" | "smash"
        // Formulas, and those of chemistry:
        | "bm" | "boldsymbol" | "ce" | "ensuremath" | "mathbb" | "mathbf" | "mathbfit" | "mathbin" | "mathcal" | "mathclose" | "mathds"
        | "mathfrak" | "mathinner" | "mathit" | "mathnormal" | "mathop" | "mathopen" | "mathord" | "mathpunct" | "mathrel" | "mathrm"
        | "mathscr" | "mathsf" | "mathtt" | "operatorname" | "pmb" | "pu"
        // Accents and everything else above, below, and across a letter:
        | "acute" | "bar" | "bcancel" | "breve" | "cancel" | "check" | "ddot" | "dot" | "grave" | "hat" | "mathring" | "overbrace"
        | "overleftarrow" | "overline" | "overrightarrow" | "tilde" | "underbrace" | "vec" | "widehat" | "widetilde" | "xcancel" => Command::Formats(0),

        "class" | "colorbox" | "cssId" | "foreignlanguage" | "href" | "htmlClass" | "htmlData" | "htmlId" | "htmlStyle" | "hyperlink"
        | "hypertarget" | "parbox" | "raisebox" | "rotatebox" | "scalebox" | "style" | "textcolor" => Command::Formats(1),

        "fcolorbox" | "resizebox" => Command::Formats(2),

        "hphantom" | "phantom" | "vphantom" => Command::Hides,

        "color" => Command::Colors,

        // The kind of the letters:
        "bf" | "bfseries" | "boldmath" | "cal" | "em" | "it" | "itshape" | "mdseries" | "mit" | "normalcolor" | "normalfont" | "rm" | "rmfamily"
        | "sc" | "scshape" | "selectfont" | "sf" | "sffamily" | "sl" | "slshape" | "tt" | "ttfamily" | "unboldmath" | "upshape"
        // Their size:
        | "displaystyle" | "footnotesize" | "huge" | "Huge" | "large" | "Large" | "LARGE" | "normalsize" | "scriptscriptstyle"
        | "scriptsize" | "scriptstyle" | "small" | "textstyle" | "tiny"
        // The size of a bracket:
        | "big" | "Big" | "bigg" | "Bigg" | "biggl" | "Biggl" | "biggm" | "Biggm" | "biggr" | "Biggr" | "bigl" | "Bigl" | "bigm" | "Bigm"
        | "bigr" | "Bigr" | "left" | "middle" | "right"
        // Where something stands:
        | "allowbreak" | "centering" | "displaylimits" | "indent" | "leavevmode" | "limits" | "mathstrut" | "nobreak" | "noindent" | "nolimits"
        | "nonumber" | "notag" | "null" | "phantomsection" | "protect" | "raggedleft" | "raggedright" | "relax" | "strut" => Command::Switches(0),

        "fontencoding" | "fontfamily" | "fontseries" | "fontshape" | "index" | "label" | "pagecolor" | "selectlanguage" => Command::Switches(1),

        "fontsize" => Command::Switches(2),

        "enskip" | "enspace" | "hfil" | "hfill" | "hss" | "linebreak" | "medspace" | "newline" | "nobreakspace" | "qquad" | "quad" | "space"
        | "thickspace" | "thinspace" => Command::Spaces(0),

        "hspace" | "mspace" | "vspace" => Command::Spaces(1),

        _ => return None,
    })
}

/// Whether a text begins with a command. Its backslash is no escape of JSON then: `\text{` holds no tabulator,
/// and `\bf` no backspace.
pub fn begins_with_command(text: &str) -> bool {
    text.starts_with('\\') && read_command(text, 1).is_some()
}

/// Returns the parts of all commands in a text, in the order of the text. Only a text nobody sees holds further
/// parts between its command and its last brace.
///
/// The braces of anything else are no parts, not even in pairs: they belong to source code or to JSON, where a
/// reader does see them.
pub fn parts(text: &str) -> Vec<Part> {
    // Almost every text holds no command, and must not pay for the few which do:
    if !text.match_indices('\\').any(|(start, _)| begins_with_command(&text[start..])) {
        return Vec::new();
    }

    let mut parts: Vec<Part> = Vec::new();
    let mut braces: Vec<Brace> = Vec::new();
    let mut position = 0;
    while let Some(offset) = text[position..].find(['\\', '{', '}']) {
        let start = position + offset;
        position = start + 1;
        match text.as_bytes()[start] {
            b'{' => {
                // As in `{\bf all}`, where the braces belong to the command within them:
                let Some(end) = end_of_switches(text, position) else {
                    braces.push(Brace::Other);
                    continue;
                };

                braces.push(Brace::Formatted);
                parts.push(Part { role: Role::Opens, start, end });
                position = end;
            },

            b'}' => match braces.pop() {
                Some(Brace::Formatted) => parts.push(Part { role: Role::Closes, start, end: position }),
                Some(Brace::Hidden(command)) => parts[command].role = Role::Hides { until: start },
                Some(Brace::Other) | None => {},
            },

            _ => {
                let backslashes = count_backslashes(text, start);
                if backslashes > 2 {
                    // The first two are an escaped backslash, or the end of a line:
                    position = start + 2;
                    continue;
                }

                let Some((command, end)) = read_command(text, start + backslashes) else {
                    // A single backslash belongs to the character behind it, such as the brace of `\{`:
                    let escaped = text[start + 1..].chars().next().map_or(0, char::len_utf8);
                    position = start + 1 + escaped;
                    continue;
                };

                position = end;
                let role = match command {
                    Command::Switches(_) => Role::Switches,
                    Command::Spaces(_) => Role::Spaces,
                    Command::Formats(_) | Command::Colors => {
                        braces.push(Brace::Formatted);
                        Role::Opens
                    },

                    // Until its last brace is found, the text counts as a visible one, so a brace which never
                    // closes hides nothing from the scan:
                    Command::Hides => {
                        braces.push(Brace::Hidden(parts.len()));
                        Role::Opens
                    },
                };

                parts.push(Part { role, start, end });
            },
        }
    }

    parts
}

/// Counts the backslashes at `start`, but no more than three of them.
///
/// JSON and most programming languages double the backslash, so a command begins with one or with two.
fn count_backslashes(text: &str, start: usize) -> usize {
    text.as_bytes()[start..].iter().take(3).take_while(|&&byte| byte == b'\\').count()
}

/// Reads the command whose name begins at `name_start`. Returns it together with where it ends, i.e., in front
/// of the first character of its text, or behind the spaces which follow a command without any text.
fn read_command(text: &str, name_start: usize) -> Option<(Command, usize)> {
    let name_end = name_start + text.as_bytes()[name_start..].iter().take_while(|byte| byte.is_ascii_alphabetic()).count();
    let command = command_named(&text[name_start..name_end])?;

    // As in `\hspace*{1em}`:
    let behind = if text[name_end..].starts_with("*{") { name_end + 1 } else { name_end };
    match command {
        Command::Formats(arguments) => Some((command, start_of_text(text, behind, arguments)?)),
        Command::Hides => Some((command, start_of_text(text, behind, 0)?)),
        Command::Switches(arguments) | Command::Spaces(arguments) => Some((command, end_of_switch(text, behind, arguments)?)),
        Command::Colors => match start_of_text(text, behind, 1) {
            Some(end) => Some((command, end)),
            None => Some((Command::Switches(1), end_of_switch(text, behind, 1)?)),
        },
    }
}

/// Returns where the text of a command begins, i.e., behind its arguments and the brace which follows them.
fn start_of_text(text: &str, behind: usize, arguments: usize) -> Option<usize> {
    let brace = skip_options(text, skip_arguments(text, behind, arguments)?);
    text[brace..].starts_with('{').then_some(brace + 1)
}

/// Returns where a command without any text ends. LaTeX drops the spaces behind it.
fn end_of_switch(text: &str, behind: usize, arguments: usize) -> Option<usize> {
    Some(skip_spaces(text, skip_arguments(text, behind, arguments)?))
}

/// Returns where the last of the commands ends which change how the rest of their group looks, or `None` when
/// the group does not begin with one, as in `{\bf\large all}`.
fn end_of_switches(text: &str, start_of_group: usize) -> Option<usize> {
    let mut end = None;
    let mut position = skip_spaces(text, start_of_group);
    while let backslashes @ 1..=2 = count_backslashes(text, position) {
        let Some((Command::Switches(_), behind)) = read_command(text, position + backslashes) else {
            break;
        };

        position = behind;
        end = Some(behind);
    }

    end
}

/// Skips as many arguments in braces, each with the options in front of it.
///
/// An argument which holds further braces is none: these commands take a color, a width, or an address there.
/// Whatever else somebody writes there stays in the view, where the scan reads it.
fn skip_arguments(text: &str, behind: usize, arguments: usize) -> Option<usize> {
    let mut position = behind;
    for _ in 0..arguments {
        let content = skip_options(text, position);
        let content = content + text[content..].starts_with('{').then_some(1)?;

        let mut is_escaped = false;
        let (length, brace) = text[content..].bytes().enumerate().find(|&(_, byte)| {
            let is_brace = !is_escaped && matches!(byte, b'{' | b'}');
            is_escaped = !is_escaped && byte == b'\\';
            is_brace
        })?;

        position = (brace == b'}').then_some(content + length + 1)?;
    }

    Some(position)
}

/// Skips the options in brackets, such as the width in `\makebox[1cm]{`, and the spaces around them.
fn skip_options(text: &str, position: usize) -> usize {
    let mut position = skip_spaces(text, position);
    while text[position..].starts_with('[') {
        let content = position + 1;
        let Some(length) = text[content..].find(['[', ']', '{', '}']).filter(|length| text[content + length..].starts_with(']')) else {
            break;
        };

        position = skip_spaces(text, content + length + 1);
    }

    position
}

fn skip_spaces(text: &str, position: usize) -> usize {
    text.len() - text[position..].trim_start().len()
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::time::{Duration, Instant};

    /// Returns the parts of a text as they stand there, each with what it does.
    fn parts_of(text: &str) -> Vec<(&str, Role)> {
        parts(text).into_iter().map(|part| (&text[part.start..part.end], part.role)).collect()
    }

    #[test]
    fn a_command_is_found_with_everything_in_front_of_its_text() {
        for (text, expected) in [
            (r"Größe \text{日本} ß", r"\text{"),
            (r"\textbf {é}", r"\textbf {"),
            (r"\operatorname*{arg\,max}", r"\operatorname*{"),
            (r"\makebox[1cm][c]{é}", r"\makebox[1cm][c]{"),
            (r"\textcolor{red}{é}", r"\textcolor{red}{"),
            (r"\textcolor[rgb]{1,0,0}{é}", r"\textcolor[rgb]{1,0,0}{"),
            (r"\href{https://example.org/a\_b\%7B}{é}", r"\href{https://example.org/a\_b\%7B}{"),
            (r"\fcolorbox{red}{white}{é}", r"\fcolorbox{red}{white}{"),
            (r"\color{red}{é}", r"\color{red}{"),
            (r"{\bf é}", r"{\bf "),
            (r"{ \bfseries\large é}", r"{ \bfseries\large "),
            (r"{\color{red} é}", r"{\color{red} "),
            // As JSON writes them:
            (r"\\text{é}", r"\\text{"),
            (r"{\\bf é}", r"{\\bf "),
            // Behind the end of a line:
            (r"a \\\text{é}", r"\text{"),
        ] {
            assert_eq!(parts_of(text), [(expected, Role::Opens), ("}", Role::Closes)], "in {text:?}");
        }
    }

    #[test]
    fn a_command_without_a_text_ends_behind_its_spaces() {
        for (text, expected, role) in [
            (r"Größe \displaystyle  日本", r"\displaystyle  ", Role::Switches),
            (r"Größe \fontsize{12}{14}日本", r"\fontsize{12}{14}", Role::Switches),
            (r"Größe \color{red} 日本", r"\color{red} ", Role::Switches),
            (r"\left(日本)", r"\left", Role::Switches),
            (r"Größe\quad 日本", r"\quad ", Role::Spaces),
            (r"Größe \hspace{1em}日本", r"\hspace{1em}", Role::Spaces),
            (r"Größe \hspace*{1em} 日本", r"\hspace*{1em} ", Role::Spaces),
        ] {
            assert_eq!(parts_of(text), [(expected, role)], "in {text:?}");
        }
    }

    #[test]
    fn a_text_nobody_sees_ends_with_its_own_brace() {
        let text = r"Größe \phantom{日 \text{本} {é}} ß";
        let until = text.rfind('}').expect("the text holds a brace");
        assert_eq!(parts_of(text), [(r"\phantom{", Role::Hides { until }), (r"\text{", Role::Opens), ("}", Role::Closes)]);

        // It never ends, so nothing is hidden:
        assert_eq!(parts_of(r"\phantom{日 \text{本}"), [(r"\phantom{", Role::Opens), (r"\text{", Role::Opens), ("}", Role::Closes)]);
    }

    /// Only the braces of a command belong to it, no matter which others stand around them.
    #[test]
    fn every_command_ends_with_its_own_brace() {
        let text = r"{a \text{b {c} \} \textbf{d}} e} } \emph{f}";
        let starts: Vec<usize> = parts(text).iter().filter(|part| part.role == Role::Closes).map(|part| part.start).collect();
        let expected = [r"\textbf{d}", r"\textbf{d}}", r"\emph{f}"].map(|part| text.find(part).expect("the part is there") + part.len() - 1);
        assert_eq!(starts, expected);
    }

    /// A backslash means something else in most texts, and so do braces. The command behind each of them makes
    /// sure that the text is read at all.
    #[test]
    fn what_only_looks_like_a_command_is_none() {
        for text in [
            r"C:\temp\new\text\bin.txt",
            r"\\server\share\textures\{日本}",
            r"^\d{4}-\p{L}+\b{start}\s{2,}[\text]$",
            r#"{"a": "\tText\n\"ß\"", "b": {"c": "\u00fc"}}"#,
            r"{\rtf1\ansi\pard Größe\par}",
            r"\section{Größe} \title{日本} \frac{a}{b} \footnote{ß} \begin{align} \unknown{é}",
            r"\text \textbf \textcolor{red} \hspace \emphasis{é} \quadratic \textcolor{red}",
            r"\\\\text \{ß\}",
            "{Größe} } { 日本",
            r"Größe\",
        ] {
            assert_eq!(parts(text), [], "in {text:?}");
            assert_eq!(parts_of(&format!(r"{text} \text{{é}}")), [(r"\text{", Role::Opens), ("}", Role::Closes)], "in {text:?}");
        }
    }

    /// Each of these may begin something which never ends.
    #[test]
    fn a_text_full_of_beginnings_is_read_in_reasonable_time() {
        for part in [
            r"\text{", r"\text", r"\text ", r"\phantom{", r"\phantom{}", r"\textcolor{", r"\textcolor{a}", r"\href{\{", r"\makebox[", r"\makebox[]", "[]", r"{\bf", r"{\bf ",
            r"{\color{a}", r"\color{a}", r"\color{a", r"\", r"\\", "{", "}", "{}", "{ ", r"\hspace{日",
        ] {
            let text = format!(r"\text{{a}}\makebox{}", part.repeat(400_000 / part.len()));
            let started = Instant::now();
            let _ = parts(&text);
            assert!(started.elapsed() < Duration::from_secs(5), "{part:?} took {:?}", started.elapsed());
        }
    }
}