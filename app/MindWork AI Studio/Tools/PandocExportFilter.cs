namespace AIStudio.Tools;

/// <summary>
/// The Lua filter which keeps Pandoc, and whoever opens its document, from loading what an answer names.
/// </summary>
/// <remarks>
/// Without it, Pandoc loads the images of an answer while it writes a Word or OpenDocument file: from the internet, where
/// the address alone may carry off something out of the chat, and from the disk, whose files would end up in the document.
/// A web page would do the same when somebody opens it, and run the scripts of the answer as well.
///
/// The rules are those of the chat, see MarkdownDisplayExtension: an embedded image stays, one from the web becomes a
/// link which names its server, any other one its description. Two things differ. A link may also lead to a file or an FTP
/// server, as in a document which is written into a Word template: the sources of an answer name local documents. And the
/// name of a server stays as written, e.g., with its umlauts, because Lua cannot turn it into its ASCII form.
///
/// Only a web page takes over HTML; Pandoc drops the tags for any other document. The one for a line break would take the
/// line break with it, so that the words around it stick together. So it becomes a real one, see LineBreakTagExtension.
///
/// A LaTeX document takes over a formula as the model wrote it, and TeX reads files and runs code also from within one:
/// \input would put a local file into the PDF of whoever typesets the document. Such a formula becomes text. The rules of
/// PandocFormulaRules, which prepare all other formulas for the document, run after the rules here.
///
/// Pandoc reads a filter from a file only, so this one lies in the temporary folder of AI Studio during the export. When
/// Pandoc cannot read or run it, Pandoc writes no document.
/// </remarks>
public sealed class PandocExportFilter : IDisposable
{
    private static readonly ILogger LOGGER = Program.LOGGER_FACTORY.CreateLogger(nameof(PandocExportFilter));

    /// <remarks>
    /// The filter needs Pandoc 2.17 or newer, for walk. The export was verified with Pandoc 3.8.3 and 3.15.
    /// </remarks>
    private const string LUA =
        """
        -- The schemes a link of the document may have. A link into the document itself needs none.
        local LINK_SCHEMES = { http = true, https = true, mailto = true, tel = true, file = true, ftp = true }

        -- The HTML tags which a document may keep, as long as they carry no attributes.
        local FORMATTING_TAGS = {
          b = true, br = true, del = true, em = true, i = true, ins = true, kbd = true, mark = true, s = true,
          small = true, strong = true, sub = true, sup = true, u = true, wbr = true
        }

        -- The metadata which a document may take from an answer; the title of an HTML page comes from AI Studio.
        local METADATA = { title = true, subtitle = true, author = true, date = true, abstract = true, pagetitle = true }

        -- The address as a browser reads it, which skips control characters and white space. The classes of Lua, such as %c,
        -- follow the language of the system and take a part of a character beyond ASCII for a control character.
        local function cleaned(address)
          return (address:gsub('[\0-\31\127]', ''):gsub('^ +', ''))
        end

        local function scheme_of(address)
          local scheme = cleaned(address):match('^(%a[%w+.-]*):')
          return scheme and scheme:lower()
        end

        -- The server which a browser would contact for a web address, or nil when we cannot tell. Whatever stands before
        -- an @ is only the name of a user, and a browser reads a backslash as a slash. Pandoc writes characters beyond ASCII
        -- as their bytes, such as %C3%B6 for an "ö", and a browser turns these back.
        local function server_of(address)
          local authority = cleaned(address):match('^%a+://([^/\\?#]+)')
          if not authority then
            return nil
          end

          local server = authority:gsub('^.*@', ''):gsub(':%d*$', '')
          server = server:gsub('%%(%x%x)', function(byte) return string.char(tonumber(byte, 16)) end)
          if server:match('^[%w._\128-\255-]+$') and utf8.len(server) or server:match('^%[[%x:.]+%]$') then
            -- The lower of Lua itself follows the language of the system as well:
            return pandoc.text.lower(server)
          end
        end

        local function is_embedded(image)
          return cleaned(image.src):lower():match('^data:image/') ~= nil
        end

        local function without_links(inlines)
          return inlines:walk { Link = function(link) return link.content end }
        end

        -- What stands for an image: its description, or else its address.
        local function text_of(image)
          if #image.caption > 0 then
            return without_links(image.caption)
          end

          if scheme_of(image.src) == 'data' then
            return pandoc.Inlines {}
          end

          return pandoc.Inlines { pandoc.Str(image.src) }
        end

        -- The commands through which TeX reads or writes a file, loads something, leads somewhere, or runs code, and those
        -- which build the name of a command out of text or change how TeX reads the text behind them. No formula needs them.
        local REACHING_COMMANDS = {}
        for command in ([[
          input include includeonly endinput InputIfFileExists IfFileExists openin read readline openout closeout write
          immediate special font usepackage RequirePackage documentclass LoadClass bibliography includegraphics graphicspath
          verbatiminput lstinputlisting ShellEscape DelayedShellEscape directlua latelua luafunction luadef luabytecode
          pdfobj pdfximage pdfextension pdffeedback pdfliteral pdfannot pdfoutline pdfcatalog pdfstartlink
          saveimageresource useimageresource pdffiledump pdffilesize pdfmdfivesum pdffilemoddate filedump filesize
          mdfivesum filemoddate XeTeXpicfile XeTeXpdffile href url nolinkurl hyperref hyperlink hyperimage Acrobatmenu
          csname UseName ExpandArgs csuse csdef csletcs catcode scantokens scantextokens makeatletter ExplSyntaxOn
        ]]):gmatch('%a+') do
          REACHING_COMMANDS[command] = true
        end

        local function reaches_beyond(formula)
          -- TeX reads ^^5c as a backslash:
          if formula:find('^^', 1, true) then
            return true
          end

          -- A line break in a formula, \\, starts no command:
          local commands = formula:gsub('\\\\', ' ')
          for command in commands:gmatch('\\([A-Za-z]+)') do
            if REACHING_COMMANDS[command] then
              return true
            end
          end

          -- An environment runs the command of its name, so \begin{input} is \input, and a name which is no plain
          -- word may become one:
          for start in commands:gmatch('\\begin%f[^A-Za-z]()') do
            local environment = commands:match('^%s*{%s*([A-Za-z]+%*?)%s*}', start)
            if not environment or REACHING_COMMANDS[environment] then
              return true
            end
          end

          return false
        end

        local function is_line_break_tag(inline)
          return inline.t == 'RawInline' and inline.text:match('^</?[Bb][Rr][ \t\r\n/>]') ~= nil
        end

        local function is_white_space(inline)
          return inline ~= nil and (inline.t == 'Space' or inline.t == 'SoftBreak')
        end

        local function is_formatting(html)
          local tag = html:match('^%s*</?(%a+)%s*/?>%s*$')
          return tag ~= nil and FORMATTING_TAGS[tag:lower()] == true
        end

        local rules = {
          -- An answer may start with metadata, which would also bring styles and scripts into the document.
          {
            Meta = function(meta)
              for name in pairs(meta) do
                if not METADATA[name] then
                  meta[name] = nil
                end
              end

              return meta
            end
          },
          -- An image inside a link cannot become a link of its own.
          {
            Link = function(link)
              link.content = link.content:walk {
                Image = function(image)
                  if not is_embedded(image) then
                    return text_of(image)
                  end
                end
              }

              return link
            end
          },
          {
            Image = function(image)
              if is_embedded(image) then
                return nil
              end

              local text = text_of(image)
              local scheme = scheme_of(image.src)
              local server = (scheme == 'http' or scheme == 'https') and server_of(image.src)
              if not server then
                return text
              end

              if #image.caption > 0 then
                text:insert(pandoc.Space())
                text:insert(pandoc.Str('(' .. server .. ')'))
              end

              return pandoc.Link(text, image.src)
            end
          },
          {
            Link = function(link)
              if cleaned(link.target):sub(1, 1) == '#' or LINK_SCHEMES[scheme_of(link.target)] then
                return nil
              end

              return link.content
            end
          }
        }

        -- Only a web page would take over the HTML of an answer, scripts included. It shows it as text, as the chat does.
        if FORMAT:match('html') then
          table.insert(rules, {
            RawInline = function(raw)
              if not is_formatting(raw.text) then
                return pandoc.Str(raw.text)
              end
            end,
            RawBlock = function(raw)
              if not is_formatting(raw.text) then
                return pandoc.Para { pandoc.Str(raw.text) }
              end
            end
          })
        else
          table.insert(rules, {
            Inlines = function(inlines)
              local result = pandoc.Inlines {}
              local follows_tag = false
              for _, inline in ipairs(inlines) do
                if is_line_break_tag(inline) then
                  -- The white space around the tag would start the next line:
                  while is_white_space(result[#result]) do
                    result:remove()
                  end

                  result:insert(pandoc.LineBreak())
                  follows_tag = true
                elseif not (follows_tag and is_white_space(inline)) then
                  result:insert(inline)
                  follows_tag = false
                end
              end

              return result
            end
          })
        end

        if FORMAT == 'latex' then
          table.insert(rules, {
            Math = function(math)
              if reaches_beyond(math.text) then
                return pandoc.Code(math.text)
              end
            end
          })
        end
        """;

    private PandocExportFilter(string filePath) => this.FilePath = filePath;

    /// <summary>
    /// The path of the file which holds the filter.
    /// </summary>
    public string FilePath { get; }

    /// <summary>
    /// Writes the filter into a file of its own for one export.
    /// </summary>
    /// <param name="token">The token to cancel the export.</param>
    /// <returns>The filter; disposing of it deletes its file.</returns>
    public static async Task<PandocExportFilter> CreateAsync(CancellationToken token = default)
    {
        var filter = new PandocExportFilter(TemporaryFiles.GetFilePath(".lua"));
        try
        {
            // The rules for formulas come last, so that they find only what the rules above let through:
            await File.WriteAllTextAsync(filter.FilePath, $"{LUA}\n\n{PandocFormulaRules.LUA}\n\nreturn rules", token);
            return filter;
        }
        catch
        {
            filter.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        try
        {
            File.Delete(this.FilePath);
        }
        catch (Exception exception)
        {
            LOGGER.LogWarning(exception, "The temporary filter '{Path}' of an export could not be deleted. It is deleted on the next start.", this.FilePath);
        }
    }
}