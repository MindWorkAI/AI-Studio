-- The terms of the glossary, an example. Replace them by the terms of your organization.
--
-- A file loaded with require returns a value, here a list. Each term has a name, the
-- area it belongs to, and an explanation. Other names and the address of a web page
-- are optional.

return {
    {
        name = "Travel request",
        other_names = { "Business trip form" },
        area = "ADMINISTRATION",
        explanation = "The form every business trip needs before anything is booked. Your team lead approves it.",
        url = "https://intranet.example.org/travel-request",
    },
    {
        name = "Cost center",
        other_names = { "CC" },
        area = "ADMINISTRATION",
        explanation = "The four-digit number which expenses are booked to. Every team has one of its own.",
    },
    {
        name = "Change board",
        other_names = { "CAB" },
        area = "IT",
        explanation = "The group which approves changes to central systems. It meets every Tuesday.",
        url = "https://intranet.example.org/change-board",
    },
    {
        name = "Jour fixe",
        other_names = { "Weekly", "Teamrunde" },
        area = "GENERAL",
        explanation = "The weekly meeting of a team, held at the same time every week.",
    },
}