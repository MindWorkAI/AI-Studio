require("icon")
local glossary = require("lib/glossary")

-- ------
-- This is an example of a tool plugin: a small glossary, which the AI looks terms up in.
-- Please replace the placeholders and assign a valid ID. All IDs should be lower-case.
--
-- Tool plugins are a prototype. AI Studio offers their tools only while the preview feature
-- "Tool plugins" is switched on in the app settings. Until its release, the contract below
-- may still change.
--
-- The file README.md next to this one explains every table and every rule.
-- ------

-- The ID for this plugin:
ID = "00000000-0000-0000-0000-000000000000"

-- The icon of the plugin, shown on the plugin page. Optional:
ICON_SVG = SVG

-- The name of the plugin. Users see it in front of the title of every tool:
NAME = "<Company Name> - Glossary"

-- The description of the plugin:
DESCRIPTION = "Lets the AI look up the terms of <Company Name>"

-- The version of the plugin:
VERSION = "1.0.0"

-- When this plugin was last changed, in UTC, formatted as YYYY-MM-DDTHH:MM:SSZ. Optional.
LAST_CHANGED = "2025-12-31T12:00:00Z"

-- The type of the plugin:
TYPE = "TOOL"

-- The authors of the plugin:
AUTHORS = {"<Company Name>"}

-- The support contact for the plugin:
SUPPORT_CONTACT = "<IT Department of Company Name>"

-- The source URL for the plugin. Can be a HTTP(S) URL or a mailto link:
SOURCE_URL = "<Any internal Git repository>"

-- The categories for the plugin:
CATEGORIES = { "CORE" }

-- The target groups for the plugin:
TARGET_GROUPS = { "EVERYONE" }

-- The flag for whether the plugin is maintained:
IS_MAINTAINED = true

-- When the plugin is deprecated, this message will be shown to users:
DEPRECATION_MESSAGE = ""

-- The namespace of the plugin: a lowercase letter, followed by 1 to 15 lowercase letters,
-- digits, or underscores. It stands in front of the key of every tool and collection, so
-- the tool look_up_term below has the ID acme_glossary__look_up_term.
--
-- Choose a namespace nobody else uses, e.g., one starting with the name of your organization,
-- and keep it: the selections and the settings of your users refer to it.
NAMESPACE = "acme_glossary"

-- ------
-- Connections: what users enter in the tool settings. Optional.
-- ------
--
-- A field marked as Secret, such as a password, is kept in the keyring of the operating
-- system. Your code never sees it. This example needs no settings:
--
-- CONNECTIONS = {
--     ["hr_db"] = {
--         ["Name"] = "HR database",
--         ["Fields"] = {
--             ["server"] = { ["Title"] = "Server", ["Required"] = true },
--             ["password"] = { ["Title"] = "Password", ["Secret"] = true, ["Required"] = true },
--         },
--     },
-- }

-- ------
-- Permissions: what the plugin may do beyond computing in Lua. Optional.
-- ------
--
-- This version of AI Studio offers no kind of permission yet. A plugin which declares one is
-- not loaded, so leave the table out.

-- ------
-- Collections: the tools which users select together. Required.
-- ------
--
-- Every tool belongs to exactly one collection.
COLLECTIONS = {
    ["glossary"] = {
        -- What users read in the tool selection:
        ["Name"] = "Glossary",
        ["Description"] = "Explains the terms of <Company Name>.",

        -- What a model reads which chooses tools, e.g., for a new assistant:
        ["DescriptionForLLM"] = "Explains terms, abbreviations, and names which are specific to the organization of the user.",

        -- Instructions for the model about all tools of this collection. Optional:
        ["SystemPrompt"] = "Look a term up before you explain it from your own knowledge: in this organization, it may mean something else.",

        -- The confidence a provider needs at least to get these tools and their results. Optional
        -- without permissions. One of NONE, UNTRUSTED, VERY_LOW, LOW, MODERATE, MEDIUM, HIGH:
        ["MinimumConfidence"] = "NONE",

        -- Who may read the results. Optional without permissions. ALLOW_ANY, or SELF_HOSTED for
        -- providers only which are self-hosted or trusted by your organization:
        ["DataSecurity"] = "ALLOW_ANY",

        -- The keys of the tools, in the order in which they are listed:
        ["Tools"] = { "look_up_term", "list_terms" },
    },
}

-- ------
-- Tools: what the AI can call. Required.
-- ------
TOOLS = {
    ["look_up_term"] = {
        -- What users read:
        ["Title"] = "Look up a term",
        ["Description"] = "Finds a term in the glossary and explains it.",

        -- What the model reads to decide when to call the tool:
        ["DescriptionForLLM"] = "Looks a term, an abbreviation, or a name up in the glossary of the organization, and returns its explanation.",

        -- What users read when they confirm a call. Whole sentences which say what the call does and
        -- show every value it passes on. The first one names required parameters only, since it always
        -- appears; a sentence with a parameter which the AI left out is left out as well:
        ["Confirmation"] = {
            "The AI wants to look up '{term}' in the glossary.",
            "It looks only at the terms of the area '{area}'.",
        },

        -- READ for a tool which only reads, WRITE for one which changes something. Tools which
        -- write are not offered yet:
        ["Effect"] = "READ",

        -- How long a call may take. Optional, 30 seconds by default, and 120 at most:
        ["TimeoutSeconds"] = 10,

        -- The arguments, as a JSON schema:
        ["Parameters"] = {
            ["type"] = "object",
            ["properties"] = {
                ["term"] = { ["type"] = "string", ["description"] = "The term to look up, or a part of it." },
                ["area"] = { ["type"] = "string", ["description"] = "Leave it out to search every area.", ["enum"] = { "ADMINISTRATION", "IT", "GENERAL" } },
            },
            ["required"] = { "term" },
        },

        -- Runs the call. args holds the arguments, which AI Studio has checked against Parameters.
        -- ctx holds what AI Studio provides, see README.md:
        ["Execute"] = function(args, ctx)
            local found = glossary.find(args.term, args.area)
            ctx.log.info("Found " .. #found .. " term(s).")
            if #found == 0 then
                return "The glossary has no such term. The tool which lists the terms shows what it explains."
            end

            local entries = {}
            local sources = {}
            for _, term in ipairs(found) do
                entries[#entries + 1] = { name = term.name, other_names = term.other_names, area = term.area, explanation = term.explanation }
                if term.url then
                    sources[#sources + 1] = { title = term.name, url = term.url }
                end
            end

            -- The model reads json. The sources appear below the answer:
            return { json = { terms = entries }, sources = sources }
        end,
    },

    ["list_terms"] = {
        ["Title"] = "List the terms",
        ["Description"] = "Lists the terms which the glossary explains.",
        ["DescriptionForLLM"] = "Lists the names of the terms in the glossary of the organization, without their explanations.",
        ["Confirmation"] = {
            "The AI wants to see which terms the glossary explains.",
            "It looks only at the terms of the area '{area}'.",
        },
        ["Effect"] = "READ",
        ["Parameters"] = {
            ["type"] = "object",
            ["properties"] = {
                ["area"] = { ["type"] = "string", ["description"] = "Leave it out to list the terms of every area.", ["enum"] = { "ADMINISTRATION", "IT", "GENERAL" } },
            },
        },
        ["Execute"] = function(args, ctx)
            return { json = { terms = glossary.names(args.area) } }
        end,
    },
}