using System.Text.Json;
using Services;

namespace nrsdev_langapp_api.Tests;

public class ClerkUserInfoTests
{
    [Theory]
    [InlineData("""{"email":"ana@example.com","name":"Ana Ruiz"}""", "ana@example.com", "Ana Ruiz")]
    [InlineData("""{"email":"ana@example.com","given_name":"Ana","family_name":"Ruiz"}""", "ana@example.com", "Ana Ruiz")]
    [InlineData("""{"given_name":"Ana"}""", null, "Ana")]
    [InlineData("""{"email":" ","name":""}""", null, null)]
    [InlineData("""{"sub":"user_1"}""", null, null)]
    public void Parse_ReadsEmailAndName(string json, string? email, string? name)
    {
        using var document = JsonDocument.Parse(json);

        Assert.Equal(new UserProfile(email, name), ClerkUserInfo.Parse(document.RootElement));
    }
}
