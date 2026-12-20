using static AIStudio.Tools.TemplatePlaceholders.TemplatePlaceholderKind;

namespace AIStudio.Tools.TemplatePlaceholders;

public static partial class PlaceholderCatalog
{
    private static TemplatePlaceholder[] Business() =>
    [
        Of("invoice.number", TEXT, "the number of the invoice"),
        Of("invoice.date", DATE, "the date of the invoice"),
        Of("invoice.servicePeriod", TEXT, "the date or period of the service which the invoice charges"),
        Of("quote.number", TEXT, "the number of the quote"),
        Of("quote.date", DATE, "the date of the quote"),
        Of("quote.validUntil", DATE, "the date until which the quote is valid"),
        Of("order.number", TEXT, "the number of the order"),
        Of("order.date", DATE, "the date of the order"),
        Of("customer.number", TEXT, "the number of the customer"),
        Of("delivery.address", LINES, "the delivery address, one line per line of the address"),
        Of("delivery.date", DATE, "the date of the delivery"),
        Of("lineItems", CONTENT, "the items of an invoice, quote, or order, as one table or list"),
        Of("lineItem.position", TEXT, "the position number of an item"),
        Of("lineItem.description", TEXT, "what an item is"),
        Of("lineItem.quantity", NUMBER, "the quantity of an item"),
        Of("lineItem.unit", TEXT, "the unit of the quantity of an item, e.g., hours or pieces"),
        Of("lineItem.unitPrice", NUMBER, "the price per unit of an item"),
        Of("lineItem.taxRate", NUMBER, "the tax rate of an item"),
        Of("lineItem.amount", NUMBER, "the amount of an item"),
        Of("total.net", NUMBER, "the total amount without taxes"),
        Of("total.tax", NUMBER, "the amount of the taxes"),
        Of("total.taxRate", NUMBER, "the tax rate"),
        Of("total.gross", NUMBER, "the total amount with taxes"),
        Of("total.discount", NUMBER, "the discount"),
        Of("total.currency", TEXT, "the currency of the amounts"),
        Of("total.calculation", CONTENT, "how the total amount is calculated"),
    ];
}