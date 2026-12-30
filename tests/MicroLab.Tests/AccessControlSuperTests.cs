using MicroLab.App;

namespace MicroLab.Tests;

public sealed class AccessControlSuperTests
{
    private static (AccessControlStore Store, string Directory) CreateStore()
    {
        string directory = Path.Combine(Path.GetTempPath(), "MicroLab.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return (new AccessControlStore(Path.Combine(directory, "access-control.json")), directory);
    }

    [Fact]
    public void SuperAccount_IsBuiltInHiddenFromLists_AndAuthenticatesWithInitialPassword()
    {
        var (store, directory) = CreateStore();
        try
        {
            Assert.DoesNotContain(store.GetAccounts(), account => account.Role == AccessRole.Super);
            Assert.Contains(store.GetAccounts(), account => account.Role == AccessRole.Admin);

            AuthenticatedIdentity? identity = store.AuthenticateSuper("Super");

            Assert.NotNull(identity);
            Assert.Equal(AccessRole.Super, identity.Role);
            Assert.True(identity.MustChangePassword);
            Assert.True(identity.IsAdmin);
            Assert.True(identity.IsSuper);
            Assert.Null(store.AuthenticateSuper("неверный-пароль"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void SuperKey_IssueVerifyAndReissueInvalidatesPreviousKey()
    {
        var (store, directory) = CreateStore();
        try
        {
            string firstKey = Path.Combine(directory, "snl-super.key");
            store.IssueSuperKeyFile(firstKey);

            AuthenticatedIdentity? byKey = store.AuthenticateSuperWithKey(firstKey);
            Assert.NotNull(byKey);
            Assert.Equal(AccessRole.Super, byKey.Role);

            string tamperedKey = Path.Combine(directory, "tampered.key");
            string[] lines = File.ReadAllLines(firstKey);
            File.WriteAllLines(tamperedKey, [lines[0], lines[1] + "x"]);
            Assert.Null(store.AuthenticateSuperWithKey(tamperedKey));

            string secondKey = Path.Combine(directory, "snl-super-2.key");
            store.IssueSuperKeyFile(secondKey);
            Assert.Null(store.AuthenticateSuperWithKey(firstKey));
            Assert.NotNull(store.AuthenticateSuperWithKey(secondKey));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
