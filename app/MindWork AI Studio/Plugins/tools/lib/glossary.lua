-- Searches the glossary. The path in require always starts at the directory of the plugin,
-- also inside a file of a subdirectory.
local terms = require("data/terms")

local glossary = {}

-- Writes a name in a form which compares well: lower case, and without spaces around it.
local function normalize(text)
    return (string.lower(text):gsub("^%s+", ""):gsub("%s+$", ""))
end

local function belongs_to(term, area)
    return area == nil or term.area == area
end

-- Looks for a text in the names of a term. The last argument of string.find turns patterns
-- off: the AI may send characters which mean something in a Lua pattern, such as % or (.
local function matches(term, text)
    if string.find(normalize(term.name), text, 1, true) then
        return true
    end

    for _, other_name in ipairs(term.other_names or {}) do
        if string.find(normalize(other_name), text, 1, true) then
            return true
        end
    end

    return false
end

-- Returns the terms whose names contain the text, only those of the area if there is one.
function glossary.find(text, area)
    local normalized_text = normalize(text)
    local found = {}
    if normalized_text == "" then
        return found
    end

    for _, term in ipairs(terms) do
        if belongs_to(term, area) and matches(term, normalized_text) then
            found[#found + 1] = term
        end
    end

    return found
end

-- Returns the names of all terms, only those of the area if there is one.
function glossary.names(area)
    local names = {}
    for _, term in ipairs(terms) do
        if belongs_to(term, area) then
            names[#names + 1] = term.name
        end
    end

    return names
end

return glossary