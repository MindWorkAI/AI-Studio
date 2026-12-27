namespace AIStudio.Tools;

/// <summary>
/// The part of the Lua filter for Pandoc which writes a chemical formula, such as \ce{2H2 + O2 -> 2H2O}, as a mathematical one.
/// </summary>
/// <remarks>
/// Pandoc does not know the notation of mhchem. The function "chemistry_to_math" knows what models write with it: elements,
/// charges, isotopes, amounts, reactions with labels above and below their arrow, bonds, states, and more. It is strict: with
/// anything else in the formula, it returns nothing, and the document shows the LaTeX of the model. A formula nobody can
/// read is a nuisance, a wrong one is worse.
///
/// An OpenDocument file needs a notation of its own. LibreOffice does not draw what Pandoc writes, it translates it into its
/// own language first, and there it stops at many a sign which stands without a neighbor. As text, every sign is safe. Word
/// takes text out of the font of the formula, so the other formats get the usual commands. Whoever changes the notation
/// looks at the result in LibreOffice, with the Pandoc of AI Studio as well as with the latest one: they write it differently.
///
/// See https://mhchem.github.io/MathJax-mhchem/ for the notation.
/// </remarks>
internal static class PandocChemistryRules
{
    /// <summary>
    /// The functions, which PandocFormulaRules calls. "chemistry_to_math" reads arrows, bonds, and minus signs only in ASCII.
    /// </summary>
    public const string LUA =
        """
        local IS_OPEN_DOCUMENT = FORMAT == 'odt'

        -- An index or exponent without anything before it, such as the numbers of an isotope, gets an invisible sign, since
        -- Word shows an empty box there:
        local NOTHING = '{\\text{\u{200B}}}'

        -- Writes letters upright, such as those of an element.
        local function upright(letters)
          return (IS_OPEN_DOCUMENT and '\\text{' or '\\mathrm{') .. letters .. '}'
        end

        -- Writes a sign with its command, or as text in an OpenDocument file.
        local function sign(character, command)
          return IS_OPEN_DOCUMENT and '\\text{' .. character .. '}' or command
        end

        -- Writes an arrow with what stands above and below it, if anything.
        local function labeled_arrow(arrow, above, below)
          if IS_OPEN_DOCUMENT then
            -- The space at the end keeps the index of a label, such as that of k_1, within the label:
            above = above and '{' .. above .. '\\,}'
            below = below and '{' .. below .. '\\,}'
            if arrow.labeled and (above or below) then
              return arrow.labeled .. (below and '[' .. below .. ']' or '') .. (above or '{}')
            end

            return '\\text{' .. arrow.character .. '}' .. (above and '^' .. above or '') .. (below and '_' .. below or '')
          end

          local formula = above and '\\overset{' .. above .. '}{' .. arrow.command .. '}' or arrow.command
          return below and '\\underset{' .. below .. '}{' .. formula .. '}' or formula
        end

        local chemistry_to_math
        do
          local EQUILIBRIUM = { character = '⇌', command = '\\rightleftharpoons' }

          -- The longer arrows come first, since they start like the shorter ones.
          local ARROWS = {
            { pattern = '<=>>', arrow = EQUILIBRIUM },
            { pattern = '<<=>', arrow = EQUILIBRIUM },
            { pattern = '<=>', arrow = EQUILIBRIUM },
            { pattern = '<%->', arrow = { character = '↔', command = '\\longleftrightarrow' } },
            { pattern = '%->', arrow = { character = '→', command = '\\longrightarrow', labeled = '\\xrightarrow' } },
            { pattern = '<%-', arrow = { character = '←', command = '\\longleftarrow', labeled = '\\xleftarrow' } }
          }

          local BONDS = { ['-'] = sign('−', '{-}'), ['='] = sign('=', '{=}'), ['#'] = sign('≡', '{\\equiv}') }
          local SEPARATORS = { [','] = ',\\,', ['/'] = sign('/', '/'), ['|'] = sign('|', '\\mid ') }

          -- After one of these, a number counts the atoms before it. After anything else, it is an amount:
          local COUNTED = { element = true, bracket = true, script = true }

          -- Next to one of these, a space of the source means nothing:
          local SPACED = { start = true, arrow = true, operator = true, amount = true, space = true }

          -- Writes a charge or an index. Its letters stand upright, except for a variable, such as n.
          local function script_of(content)
            if content:find('\\', 1, true) then
              return '{' .. content .. '}'
            end

            if content:find('^%(%l+%)$') then
              return '{' .. upright(content) .. '}'
            end

            content = content:gsub('%a+', function(letters)
              return (#letters > 1 or letters:find('%u')) and upright(letters) or letters
            end)

            -- The point of a radical:
            content = content:gsub('^%.([+-]?)', function(charge)
              return sign('•' .. charge:gsub('-', '−'), '\\bullet ' .. charge)
            end)

            return '{' .. content .. '}'
          end

          -- Writes what stands above or below an arrow: a chemical formula, or else plain text.
          local function label_of(label)
            local text = label:sub(2, -2):match('^%s*(.-)%s*$')
            return chemistry_to_math(text) or not text:find('[\\{}$^_%%#&~]') and '\\text{' .. text .. '}' or nil
          end

          chemistry_to_math = function(chemistry)
            local rest = chemistry:match('^%s*(.-)%s*$')
            local parts = pandoc.List {}
            local previous = 'start'
            local found

            -- Takes what matches off the rest of the formula.
            local function take(pattern)
              found = { rest:match('^(' .. pattern .. ')') }
              if found[1] then
                rest = rest:sub(#found[1] + 1)
                return true
              end
            end

            local function write(formula, kind)
              parts:insert(formula)
              previous = kind
            end

            local function take_arrow()
              for _, candidate in ipairs(ARROWS) do
                if take(candidate.pattern) then
                  return candidate.arrow
                end
              end
            end

            while rest ~= '' do
              local arrow = take_arrow()
              if arrow then
                local labels = {}
                for place = 1, 2 do
                  if take('%b[]') and not found[1]:find('^%[%s*%]$') then
                    labels[place] = label_of(found[1])
                    if not labels[place] then
                      return nil
                    end
                  end
                end

                write(' ' .. labeled_arrow(arrow, labels[1], labels[2]) .. ' ', 'arrow')

              -- Between spaces, + and - add, v is a precipitate, and ^ is a gas:
              elseif take('%s+([+-])%s+') or previous == 'start' and take('([+-])%s+') then
                write(' ' .. found[2] .. ' ', 'operator')
              elseif take('%s+v%f[%s\0]') then
                write(sign('↓', '\\downarrow '), 'element')
              elseif take('%s+%^%f[%s\0]') then
                write(sign('↑', '\\uparrow '), 'element')
              elseif take('%s+') then
                if not SPACED[previous] and not rest:find('^<?<?[-=]+>') and not rest:find('^<%-') then
                  write('\\,', 'space')
                end

              -- Charges and indices. Without anything before them, they belong to the isotope which follows:
              elseif take('([%^_])(%b{})') or take('(%^)(%d*[+-])') or take('([%^_])(%d+)') or take('([%^_])(\\%a+)') or take('([%^_])([%a*.])') then
                write((COUNTED[previous] and '' or NOTHING) .. found[2] .. script_of(found[3]:match('^{(.*)}$') or found[3]), 'script')
              elseif take('[+-]%f[%s%]%),/|_\0]') or rest:find('^[+-]%(%l+%)') and take('[+-]') then
                write('^{' .. found[1] .. '}', 'script')
              elseif COUNTED[previous] and take("'") then
                write("'", 'script')

              -- Numbers:
              elseif COUNTED[previous] and take('%d+') then
                write('_{' .. found[1] .. '}', 'script')
              elseif previous == 'bond' and rest:find('^%d') then
                return nil
              elseif take('(%d+)/(%d+)') or take('%((%d+)/(%d+)%)') then
                write('\\frac{' .. found[2] .. '}{' .. found[3] .. '}\\,', 'amount')
              elseif take('%d+[.,]%d+') or take('%d+') then
                write(found[1]:gsub(',', '{,}') .. '\\,', 'amount')
              elseif not COUNTED[previous] and take('(%l)%s+%f[%w([]') then
                write(found[2] .. '\\,', 'amount')

              -- Elements, states, brackets, and bonds:
              elseif take('%a+') then
                write(upright(found[1]), 'element')
              elseif take('%(%l+%)') then
                write(upright(found[1]), 'bracket')
              elseif take('[(%[]') then
                write(found[1], 'operator')
              elseif take('[)%]]') then
                write(found[1], 'bracket')
              elseif take('[-=#]') then
                write(BONDS[found[1]], 'bond')

              -- The water of a crystal, and what separates several formulas:
              elseif rest:find('^[.*]%s*[%w([]') and take('[.*]%s*') then
                write('\\cdot ', 'operator')
              elseif take('[,/|]') then
                write(SEPARATORS[found[1]], 'operator')

              -- Temperatures, colors, mathematics, and text:
              elseif take('°') then
                write(upright('°'), 'operator')
              elseif take('Δ') or take('∆') then
                write('\\Delta ', 'element')
              elseif take('\\t?e?x?t?color%s*(%b{})(%b{})') then
                local color, content = found[2], chemistry_to_math(found[3]:sub(2, -2))
                if not content then
                  return nil
                end

                write('\\textcolor' .. color .. '{' .. content .. '}', 'element')
              elseif take('%$([^$]+)%$') then
                write('{' .. found[2] .. '}', 'element')
              elseif take('\\%%') then
                write('\\%', 'element')
              elseif take('\\%a+') then
                local command = found[1]
                while take('%b{}') do
                  command = command .. found[1]
                end

                write(command .. ' ', 'element')
              elseif take('{([^\\{}$^_%%#&~]*)}') then
                write('\\text{' .. found[2] .. '}', 'element')
              elseif take('%b{}') then
                write(found[1], 'element')
              else
                return nil
              end
            end

            return '{' .. table.concat(parts) .. '}'
          end
        end
        """;
}