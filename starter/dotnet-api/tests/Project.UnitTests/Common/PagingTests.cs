using Project.Common;

namespace Project.UnitTests.Common;

public class PagingTests
{
    [Theory]
    [InlineData(null, null, 1, 25, 0)]
    [InlineData(3, 10, 3, 10, 20)]
    [InlineData(0, 0, 1, 1, 0)]
    [InlineData(-5, 101, 1, 100, 0)]
    [InlineData(int.MaxValue, 100, int.MaxValue, 100, 214748364600)]
    public void Page_and_size_stay_in_range(
        int? page, int? pageSize, int wantedPage, int wantedSize, long wantedOffset) =>
        Assert.Equal((wantedPage, wantedSize, wantedOffset), Paging.Normalize(page, pageSize));

    [Theory]
    [InlineData(1, 50, false, true)]
    [InlineData(2, 50, true, false)]
    [InlineData(int.MaxValue, 50, true, false)]
    public void A_page_knows_its_neighbours(int page, int totalCount, bool hasPrevious, bool hasNext)
    {
        PagedList<int> list = new([], page, 25, totalCount);

        Assert.Equal((hasPrevious, hasNext), (list.HasPreviousPage, list.HasNextPage));
    }
}
