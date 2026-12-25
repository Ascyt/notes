namespace Notes.Tests.Integration.Passwords;

/// <summary>What the table of a list and the listing around it say of what a password locks: nothing until it is unlocked.</summary>
public sealed class PasswordListTests(NotesAppFactory app) : PasswordTest(app)
{
    [Fact]
    public async Task The_values_of_a_locked_item_are_only_there_once_it_is_unlocked()
    {
        _ = Tree.File("papers/pw.md", "born:: secret value");
        _ = Tree.File("papers/" + ListDefinitions.FileName, ListDefinitions.Of("\"born\": \"line\""));

        foreach (TestUser user in new[] { Users.Alice, Users.Admin })
            Assert.DoesNotContain("secret value", await BodyOf(await Client.GetAsync(user, "/papers?ordering.by=field:born")));

        (_, string? cookie) = await UnlockAsync(Users.Alice, "/papers/pw.md", FilePassword);
        Assert.Contains("secret value", await BodyOf(await GetWithCookieAsync(Users.Alice, "/papers", cookie!)));
    }

    [Fact]
    public async Task That_a_locked_directory_is_a_list_is_only_told_once_it_is_unlocked()
    {
        _ = Tree.File("safe/" + ListDefinitions.FileName, ListDefinitions.Of(""));
        Assert.DoesNotContain("lists-group", await BodyOf(await Client.GetAsync(Users.Alice, "/")));

        (_, string? cookie) = await UnlockAsync(Users.Alice, "/safe", SafePassword);
        Assert.Contains("lists-group", await BodyOf(await GetWithCookieAsync(Users.Alice, "/", cookie!)));
    }
}
