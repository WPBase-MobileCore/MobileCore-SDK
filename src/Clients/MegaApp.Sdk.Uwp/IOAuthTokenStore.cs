using System.Threading.Tasks;

namespace MegaApp.Sdk.Uwp
{
    public interface IOAuthTokenStore
    {
        Task<OAuthTokenSet> LoadAsync();

        Task SaveAsync(OAuthTokenSet tokens);

        Task ClearAsync();
    }
}
