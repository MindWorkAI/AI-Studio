using System.Globalization;

using AIStudio.Tools.Mathematics;
using AIStudio.Tools.Mathematics.NumericalMatrices;
using AIStudio.Tools.Security;

namespace AIStudio.Tools.CalculationResults;

/// <summary>
/// Reads the stored results which a model names in the arguments of a call, such as r1 in place of a vector or a matrix.
/// </summary>
/// <remarks>
/// Every tool which computes with stored results finds and reads them through this class, so that an ID means the same
/// everywhere. A refusal says which results there are, since a model may remember an ID wrongly, or one whose answer is
/// gone.<br/><br/>
/// A matrix with a single column counts as a vector, and a vector as such a matrix: both are the same entries, and which of
/// the two a result was stored as only says how it was computed.<br/><br/>
/// An ID cannot be mistaken for a formula: the Mathematics tools refuse r1 as a name and read only r_1 as one, see
/// MathExpressionReader.
/// </remarks>
public static class StoredResultArguments
{
    /// <summary>
    /// How many results a refusal names, so that a long chat does not fill the context of the model with them.
    /// </summary>
    private const int MAX_NAMED_RESULTS = 20;

    /// <summary>
    /// How many digits a decimal is taken to have when nobody knows how many of them are certain.
    /// </summary>
    private const int WRITTEN_DIGITS = NumericalDecimals.DIGITS;

    /// <summary>
    /// Finds the stored vector which a list of entries stands for.
    /// </summary>
    /// <remarks>
    /// Reads no file: the kind and the number of the entries stand in the reference.
    /// </remarks>
    /// <param name="entries">The entries as the model wrote them.</param>
    /// <param name="name">What a refusal calls the vector, beginning a sentence, e.g., Vector 1.</param>
    /// <param name="store">The results of the conversation, or null when it has none.</param>
    /// <returns>The reference, or null when the model wrote the entries out.</returns>
    /// <exception cref="ArgumentException">The vector names a result which Find refuses, which has several columns, or which stands next to other entries.</exception>
    public static StoredCalculationResult? FindVector(IReadOnlyList<string> entries, string name, CalculationResultStore? store)
    {
        var index = IndexOfId(entries);
        if (index < 0)
            return null;

        if (entries.Count > 1)
            throw new ArgumentException($"{name} has '{entries[index]}' as its entry {index + 1}. This is the ID of a stored result, which stands for a whole vector and never for one of its entries.");

        var result = Find(entries[index], name, store);
        return result is { Kind: CalculationResultKind.VECTOR or CalculationResultKind.MATRIX, ColumnCount: 1 }
            ? result
            : throw new ArgumentException($"{name} is the stored result {result.DescriptionForModel}, which is no vector. {DescribeResults(store)}");
    }

    /// <summary>
    /// Finds the stored matrix which a list of rows stands for.
    /// </summary>
    /// <remarks>
    /// Reads no file: the kind and the size stand in the reference.
    /// </remarks>
    /// <param name="rows">The rows as the model wrote them.</param>
    /// <param name="name">What a refusal calls the matrix, beginning a sentence, e.g., The matrix.</param>
    /// <param name="store">The results of the conversation, or null when it has none.</param>
    /// <returns>The reference, or null when the model wrote the rows out.</returns>
    /// <exception cref="ArgumentException">The matrix names a result which Find refuses, which is neither a matrix nor a vector, or which stands next to other entries.</exception>
    public static StoredCalculationResult? FindMatrix(IReadOnlyList<IReadOnlyList<string>> rows, string name, CalculationResultStore? store)
    {
        for (var row = 0; row < rows.Count; row++)
        {
            var column = IndexOfId(rows[row]);
            if (column < 0)
                continue;

            var id = rows[row][column];
            if (rows.Count > 1 || rows[row].Count > 1)
                throw new ArgumentException($"{name} has '{id}' as entry {column + 1} of its row {row + 1}. This is the ID of a stored result, which stands for a whole matrix and never for one of its entries or rows.");

            var result = Find(id, name, store);
            return result.Kind is CalculationResultKind.MATRIX or CalculationResultKind.VECTOR
                ? result
                : throw new ArgumentException($"{name} is the stored result {result.DescriptionForModel}, which is no matrix. {DescribeResults(store)}");
        }

        return null;
    }

    /// <summary>
    /// Finds the stored result with an ID.
    /// </summary>
    /// <remarks>
    /// Refuses a result of a kind which only a newer version of AI Studio knows, since no tool could do anything with it.
    /// </remarks>
    /// <param name="id">The ID, which CalculationResultId accepts.</param>
    /// <param name="name">What a refusal calls the argument, beginning a sentence, e.g., Vector 1.</param>
    /// <param name="store">The results of the conversation, or null when it has none.</param>
    /// <returns>The reference.</returns>
    /// <exception cref="ArgumentException">There is no such result, or it comes from a newer version of AI Studio.</exception>
    public static StoredCalculationResult Find(string id, string name, CalculationResultStore? store)
    {
        if (store?.FindResults().FirstOrDefault(stored => stored.Id.Equals(id, StringComparison.Ordinal)) is not { } result)
            throw new ArgumentException($"{name} is '{id}', the ID of a stored result which does not exist. {DescribeResults(store)}");

        return result.Kind is not CalculationResultKind.UNKNOWN
            ? result
            : throw Refuse(result, store, new(CalculationResultIssue.FROM_NEWER_VERSION, "The reference of a calculation result names a kind which is not known."));
    }

    /// <summary>
    /// Says which stored results there are, for a refusal.
    /// </summary>
    /// <param name="store">The results of the conversation, or null when it has none.</param>
    public static string DescribeResults(CalculationResultStore? store)
    {
        var results = store?.FindResults() ?? [];
        if (results.Count == 0)
            return "This conversation has no stored results.";

        var named = string.Join(", ", results.TakeLast(MAX_NAMED_RESULTS).Select(result => result.DescriptionForModel));
        return results.Count <= MAX_NAMED_RESULTS
            ? $"The stored results of this conversation: {named}."
            : string.Create(CultureInfo.InvariantCulture, $"This conversation has {results.Count:N0} stored results, the last of them: {named}.");
    }

    /// <summary>
    /// Opens the file of a stored result.
    /// </summary>
    /// <param name="result">The reference, as Find returned it.</param>
    /// <param name="store">The results of the conversation.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The reader, which the caller disposes. While it reads, it may still find out that the file is damaged, see Refuse.</returns>
    /// <exception cref="ArgumentException">The file cannot be used.</exception>
    public static async Task<CalculationResultReader> OpenAsync(StoredCalculationResult result, CalculationResultStore store, CancellationToken token)
    {
        try
        {
            return await store.OpenAsync(result, token);
        }
        catch (CalculationResultException exception)
        {
            throw Refuse(result, store, exception);
        }
    }

    /// <summary>
    /// Reads the exact entries of a stored vector or matrix.
    /// </summary>
    /// <param name="result">The reference, as FindVector or FindMatrix returned it.</param>
    /// <param name="wayOut">What the model can do with a result which holds decimals only, as a sentence.</param>
    /// <param name="store">The results of the conversation.</param>
    /// <param name="guardService">Filters what the file says besides numbers.</param>
    /// <param name="reportingScope">The action the result is read for.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The entries, their condition, and how far they were checked.</returns>
    /// <exception cref="ArgumentException">The file cannot be used, holds no exact entries, or holds text which the filter removed.</exception>
    public static async Task<StoredResultEntries> ReadEntriesAsync(StoredCalculationResult result, string wayOut, CalculationResultStore store, PromptInjectionGuardService guardService, PromptInjectionReportingScope? reportingScope, CancellationToken token)
    {
        List<string[]> rows = [];
        await using var reader = await OpenAsync(result, store, token);
        var condition = reader.Header.Condition;
        try
        {
            await foreach (var row in reader.ReadRowsAsync(token))
            {
                if (row.Exact is not { } exact)
                    throw new ArgumentException($"The stored result {result.DescriptionForModel} holds decimals only and no exact entries. {wayOut}");

                rows.Add([..exact.Select((entry, column) => entry ?? throw IsMissing(result, rows.Count, column))]);
            }
        }
        catch (CalculationResultException exception)
        {
            throw Refuse(result, store, exception);
        }

        await CheckTextsAsync([..rows.SelectMany(row => row)], condition, result, guardService, reportingScope);
        return new(rows, new(result.Id, condition, reader.Header.Verification));
    }

    /// <summary>
    /// Whether a stored result has exact entries, and not only decimals from a numerical computation.
    /// </summary>
    /// <param name="result">The reference, as FindVector or FindMatrix returned it.</param>
    /// <param name="store">The results of the conversation.</param>
    /// <param name="token">The cancellation token.</param>
    /// <exception cref="ArgumentException">The file cannot be used.</exception>
    public static async Task<bool> HasExactEntriesAsync(StoredCalculationResult result, CalculationResultStore store, CancellationToken token)
    {
        await using var reader = await OpenAsync(result, store, token);
        try
        {
            await foreach (var row in reader.ReadRowsAsync(token))
                return row.Exact is not null;
        }
        catch (CalculationResultException exception)
        {
            throw Refuse(result, store, exception);
        }

        return false;
    }

    /// <summary>
    /// Reads the entries of a stored vector or matrix as numbers, for a numerical computation.
    /// </summary>
    /// <remarks>
    /// Unlike ReadEntriesAsync, it keeps no text but the formulas, since such a result may have millions of entries. Their
    /// decimals stand in for formulas which would take too long to compute.
    /// </remarks>
    /// <param name="result">The reference, as FindVector or FindMatrix returned it.</param>
    /// <param name="entries">Takes the numbers, and learns how far they may be off. It has room for as many as the reference says.</param>
    /// <param name="store">The results of the conversation.</param>
    /// <param name="guardService">Filters what the file says besides numbers.</param>
    /// <param name="reportingScope">The action the result is read for.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The condition of the result, and how far it was checked.</returns>
    /// <exception cref="ArgumentException">The file cannot be used, misses a value, holds text which the filter removed, or holds an entry which the computation cannot take.</exception>
    public static async Task<StoredResultOrigin> ReadNumbersAsync(StoredCalculationResult result, NumericalEntries entries, CalculationResultStore store, PromptInjectionGuardService guardService, PromptInjectionReportingScope? reportingScope, CancellationToken token)
    {
        var formulas = new HashSet<string>(StringComparer.Ordinal);
        var hasDecimals = false;
        await using var reader = await OpenAsync(result, store, token);
        var header = reader.Header;
        try
        {
            var rowNumber = 0;
            await foreach (var row in reader.ReadRowsAsync(token))
            {
                for (var column = 0; column < header.ColumnCount; column++)
                {
                    var exact = row.Exact?[column];
                    if (exact is null && row.Exact is not null)
                        throw IsMissing(result, rowNumber, column);

                    if (exact is not null && (NumericalEntries.IsPlainNumber(exact) || IsShortEnough(exact)))
                    {
                        entries.Add(exact);
                        continue;
                    }

                    if (row.Decimals is null)
                        throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The stored result {result.DescriptionForModel} holds formulas with more than {MathLimits.MAX_MATRIX_INPUT_LENGTH:N0} characters together, or one with more than {MathLimits.MAX_EXPRESSION_LENGTH:N0}, and no decimals for them. This is too long for a numerical computation."));

                    if (!entries.TryAddDecimal(row.Decimals[column] ?? throw IsMissing(result, rowNumber, column)))
                        throw Refuse(result, store, new(CalculationResultIssue.UNREADABLE, "A decimal in the file of a calculation result is none."));

                    hasDecimals = true;
                }

                rowNumber++;
            }
        }
        catch (CalculationResultException exception)
        {
            throw Refuse(result, store, exception);
        }
        catch (MathComputationException exception)
        {
            // The user need not confirm a call which cannot work:
            throw new ArgumentException(exception.Message, exception);
        }

        await CheckTextsAsync([..formulas], header.Condition, result, guardService, reportingScope);
        if (hasDecimals)
            entries.AllowFor(header.Error is null ? 0.5 * Math.Pow(10, 1 - Math.Clamp(header.Digits ?? WRITTEN_DIGITS, 1, WRITTEN_DIGITS)) : 0, header.Error ?? 0);

        return new(result.Id, header.Condition, header.Verification, HasUnknownError: hasDecimals && header is { Error: null, Digits: null });

        bool IsShortEnough(string formula)
        {
            if (formula.Length > MathLimits.MAX_EXPRESSION_LENGTH || !formulas.Contains(formula) && entries.FormulaLength + formula.Length > MathLimits.MAX_MATRIX_INPUT_LENGTH)
                return false;

            formulas.Add(formula);
            return true;
        }
    }

    /// <summary>
    /// Refuses a result with text which the filter removes. Without the removed part, an entry would be another one, or none at all.
    /// </summary>
    private static async Task CheckTextsAsync(IReadOnlyList<string> entries, string? condition, StoredCalculationResult result, PromptInjectionGuardService guardService, PromptInjectionReportingScope? reportingScope)
    {
        string[] texts = condition is null ? [..entries] : [..entries, condition];
        if (!texts.SequenceEqual(await StoredResultTexts.SanitizeAsync(texts, result, guardService, reportingScope), StringComparer.Ordinal))
            throw new ArgumentException($"The stored result {result.DescriptionForModel} holds text which was removed as a possible prompt injection, so nothing can be computed with it.");
    }

    /// <summary>
    /// Says why the file of a stored result cannot be used.
    /// </summary>
    /// <param name="result">The reference of the result.</param>
    /// <param name="store">The results of the conversation.</param>
    /// <param name="exception">What the store said.</param>
    /// <returns>The refusal for the model.</returns>
    public static ArgumentException Refuse(StoredCalculationResult result, CalculationResultStore store, CalculationResultException exception)
    {
        var reason = exception.Issue switch
        {
            CalculationResultIssue.MISSING => "is no longer available, since its file is missing",
            CalculationResultIssue.FROM_NEWER_VERSION => "comes from a newer version of AI Studio, whose files this version cannot read",
            _ => "cannot be read, since its file is damaged",
        };

        return new($"The stored result {result.DescriptionForModel} {reason}. {DescribeResults(store)}", exception);
    }

    private static int IndexOfId(IReadOnlyList<string> entries)
    {
        for (var index = 0; index < entries.Count; index++)
            if (CalculationResultId.TryGetNumber(entries[index], out _))
                return index;

        return -1;
    }

    private static ArgumentException IsMissing(StoredCalculationResult result, int row, int column)
    {
        var entry = result.ColumnCount == 1 ? $"Entry {row + 1}" : $"The entry in row {row + 1}, column {column + 1}";
        return new($"{entry} of the stored result {result.DescriptionForModel} is a missing value.");
    }
}