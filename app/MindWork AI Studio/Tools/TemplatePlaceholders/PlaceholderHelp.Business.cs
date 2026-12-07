namespace AIStudio.Tools.TemplatePlaceholders;

public static partial class PlaceholderHelp
{
    private static PlaceholderHelpRow[] Business() =>
    [
        Row(TB("Number of the invoice and date or period of the service"), "invoice.number", "invoice.servicePeriod"),
        Row(TB("Date of the invoice"), "invoice.date"),
        Row(TB("Number of the quote"), "quote.number"),
        Row(TB("Date of the quote and date until which it is valid"), "quote.date", "quote.validUntil"),
        Row(TB("Number of the order and of the customer"), "order.number", "customer.number"),
        Row(TB("Date of the order and of the delivery"), "order.date", "delivery.date"),
        Row(TB("Delivery address"), "delivery.address"),
        Row(TB("Items as one block"), "lineItems"),
        Row(TB("Position, description, and unit of an item"), "lineItem.position", "lineItem.description", "lineItem.unit"),
        Row(TB("Quantity, unit price, tax rate, and amount of an item"), "lineItem.quantity", "lineItem.unitPrice", "lineItem.taxRate", "lineItem.amount"),
        Row(TB("Net total, taxes, tax rate, gross total, and discount"), "total.net", "total.tax", "total.taxRate", "total.gross", "total.discount"),
        Row(TB("Currency of the amounts"), "total.currency"),
        Row(TB("How the total is calculated"), "total.calculation"),
    ];
}