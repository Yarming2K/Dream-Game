using DreamGame.Core;
using Xunit;

namespace DreamGame.Core.Tests;

/// <summary>
/// What a side knows about the machines it meets, for the contact markers: nothing is hostile until it fires on you or
/// someone sees it close up, and a hostile lost from sight comes back as only a possible one.
/// </summary>
public class ContactsTests
{
    [Fact]
    public void Something_you_only_see_on_radar_is_unknown()
    {
        var book = new ContactBook();
        book.Seen(7, 0);
        Assert.Equal(Relation.Unknown, book.RelationOf(7));
        Assert.Equal(Relation.Unknown, book.RelationOf(99));
        Assert.False(book.KnowsType(7));
    }

    [Fact]
    public void Firing_on_you_makes_it_hostile_but_doesnt_say_what_it_is()
    {
        var book = new ContactBook();
        book.HostileAct(7, 1);
        Assert.Equal(Relation.Hostile, book.RelationOf(7));
        Assert.False(book.KnowsType(7));
    }

    [Fact]
    public void Seeing_it_up_close_tells_you_what_it_is_and_that_its_hostile()
    {
        var book = new ContactBook();
        book.Identified(7, 1);
        Assert.Equal(Relation.Hostile, book.RelationOf(7));
        Assert.True(book.KnowsType(7));
    }

    [Fact]
    public void A_hostile_lost_from_sight_comes_back_as_a_possible_hostile_until_confirmed()
    {
        var book = new ContactBook();
        book.Identified(7, 0);
        book.Seen(7, 10);
        Assert.Equal(Relation.Hostile, book.RelationOf(7));
        book.Seen(7, 10 + ContactBook.LostS + 1);
        Assert.Equal(Relation.PossibleHostile, book.RelationOf(7));
        Assert.False(book.KnowsType(7));
        book.HostileAct(7, 50);
        Assert.Equal(Relation.Hostile, book.RelationOf(7));
    }

    [Fact]
    public void Bigger_things_can_be_told_apart_from_further_away()
    {
        float fighter = Contacts.IdentifyRangeM(15f, air: true, naval: false, building: false);
        float tank = Contacts.IdentifyRangeM(7f, air: false, naval: false, building: false);
        float ship = Contacts.IdentifyRangeM(100f, air: false, naval: true, building: false);
        Assert.InRange(fighter, 1800f, 2200f);
        Assert.InRange(tank, 500f, 700f);
        Assert.InRange(ship, 2800f, 3200f);
    }

    [Fact]
    public void Ranges_read_the_way_a_tag_shows_them()
    {
        Assert.Equal("420 m", Contacts.Range(420));
        Assert.Equal("4.6 km", Contacts.Range(4600));
        Assert.Equal("18 km", Contacts.Range(18400));
    }
}
