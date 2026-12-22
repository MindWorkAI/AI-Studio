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
        end

        return rules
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
            await File.WriteAllTextAsync(filter.FilePath, LUA, token);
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