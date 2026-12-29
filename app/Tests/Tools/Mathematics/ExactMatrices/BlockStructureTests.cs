using AIStudio.Tools.Mathematics.ExactMatrices;

namespace AIStudio.Tests.Tools.Mathematics.ExactMatrices;

/// <summary>
/// Checks which rows and columns of a matrix belong together, going by its zeros alone.
/// </summary>
[TestFixture]
public sealed class BlockStructureTests
{
    /// <remarks>
    /// A dot stands for 0, and a star for anything else.
    /// </remarks>
    [TestCase("*", "0")]
    [TestCase(".", "0")]
    [TestCase("**|**", "0,1")]
    [TestCase("**|.*", "0|1")]
    [TestCase("*.|**", "1|0")]
    [TestCase("..|..", "0|1")]
    [TestCase("***|.**|..*", "0|1|2")]
    [TestCase("*.*|.*.|*.*", "0,2|1")]
    [TestCase(".*.|..*|*..", "0,1,2")]
    [TestCase("**..|**..|..**|..**", "0,1|2,3")]
    [TestCase("**.*|**..|..**|..**", "0,1|2,3")]
    [TestCase("**..|**..|*.**|..**", "2,3|0,1")]
    public void FindsTheSmallestBlocks(string zeros, string expected)
    {
        var rows = zeros.Split('|');
        var matrix = ExactMatrix.Of(rows.Length, rows.Length, (row, column) => rows[row][column] == '.' ? ExactFraction.ZERO : ExactFraction.ONE);

        Assert.That(string.Join("|", BlockStructure.BlocksOf(matrix).Select(block => string.Join(",", block))), Is.EqualTo(expected));
    }

    /// <remarks>
    /// A vector with nothing but zeros outside of a block, multiplied by the matrix again and again, has other entries only in these rows.
    /// </remarks>
    [TestCase("**|.*", "0", "0")]
    [TestCase("**|.*", "1", "0,1")]
    [TestCase("***|.**|..*", "1", "0,1")]
    [TestCase("*.*|.*.|..*", "2", "0,2")]
    [TestCase("**..|**..|..**|..**", "2,3", "2,3")]
    [TestCase("**.*|**..|..**|..**", "2,3", "0,1,2,3")]
    public void FindsTheRowsAVectorOfABlockReaches(string zeros, string block, string expected)
    {
        var rows = zeros.Split('|');
        var matrix = ExactMatrix.Of(rows.Length, rows.Length, (row, column) => rows[row][column] == '.' ? ExactFraction.ZERO : ExactFraction.ONE);

        Assert.That(string.Join(",", BlockStructure.RowsReachedFrom(matrix, [..block.Split(',').Select(int.Parse)])), Is.EqualTo(expected));
    }

    [Test]
    public void NothingButZerosIsBelowTheBlocks()
    {
        var random = new Random(5);
        for (var run = 0; run < 50; run++)
        {
            var size = 1 + run % 8;
            var matrix = ExactMatrix.Of(size, size, (_, _) => random.Next(3) == 0 ? ExactFraction.ONE : ExactFraction.ZERO);
            var blocks = BlockStructure.BlocksOf(matrix);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(blocks.SelectMany(block => block), Is.EquivalentTo(Enumerable.Range(0, size)));
                for (var index = 0; index < blocks.Count; index++)
                    foreach (var row in blocks[index])
                        Assert.That(blocks.Take(index).SelectMany(block => block).All(column => matrix[row, column].IsZero), Is.True);
            }
        }
    }
}