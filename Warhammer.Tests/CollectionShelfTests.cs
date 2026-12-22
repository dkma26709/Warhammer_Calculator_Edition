using Warhammer.Models.Domain;

namespace Warhammer.Tests;

public class CollectionShelfTests
{
    [Fact]
    public void Add_NewCopy_GoesFirst()
    {
        ShelvedCollection older = Shelved("older");
        ShelvedCollection newer = Shelved("newer");

        ShelfChange change = CollectionShelf.Add([older], newer);

        Assert.True(change.Changed);
        Assert.Equal([newer, older], change.Shelf);
        Assert.Null(change.Dropped);
    }

    [Fact]
    public void Add_SameCollectionAgain_LeavesTheShelfAlone()
    {
        ShelvedCollection first = Shelved("same");
        IReadOnlyList<ShelvedCollection> shelf = [first];

        ShelfChange change = CollectionShelf.Add(shelf, Shelved("same"));

        Assert.False(change.Changed);
        Assert.Same(shelf, change.Shelf);
    }

    [Fact]
    public void Add_FullShelf_LetsTheOldestGo()
    {
        List<ShelvedCollection> full = Enumerable.Range(0, CollectionShelf.Capacity)
            .Select(index => Shelved($"copy {index}"))
            .ToList();
        ShelvedCollection newest = Shelved("newest");

        ShelfChange change = CollectionShelf.Add(full, newest);

        Assert.Equal(CollectionShelf.Capacity, change.Shelf.Count);
        Assert.Same(newest, change.Shelf[0]);
        Assert.Same(full[^1], change.Dropped);
        Assert.DoesNotContain(full[^1], change.Shelf);
    }

    [Fact]
    public void Remove_ById_KeepsTheRestInOrder()
    {
        ShelvedCollection first = Shelved("first");
        ShelvedCollection second = Shelved("second");
        ShelvedCollection third = Shelved("third");

        IReadOnlyList<ShelvedCollection> shelf = CollectionShelf.Remove([first, second, third], second.Id);

        Assert.Equal([first, third], shelf);
    }

    [Theory]
    [MemberData(nameof(EveryReason))]
    public void Describe_EveryReason_HasWords(ShelfReason reason)
    {
        Assert.False(string.IsNullOrWhiteSpace(CollectionShelf.Describe(reason)));
    }

    public static TheoryData<ShelfReason> EveryReason()
    {
        return new TheoryData<ShelfReason>(Enum.GetValues<ShelfReason>());
    }

    private static ShelvedCollection Shelved(string json)
    {
        return new ShelvedCollection
        {
            Id = Guid.NewGuid(),
            Reason = ShelfReason.ReplacedByNew,
            ShelvedAt = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero),
            Json = json,
        };
    }
}
