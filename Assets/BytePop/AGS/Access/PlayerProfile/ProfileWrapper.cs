using System;
using System.Globalization;
using AccelByte.Core;
using AccelByte.Models;
using UnityEngine;

namespace BytePop.AGS.Access.PlayerProfile
{
    public enum ProfileState { NotLoaded, Loading, Ready, Failed }

    /// <summary>Gets (or creates) the player's profile, then reads their display name and avatar, as Byte Wars does.</summary>
    public class ProfileWrapper : MonoBehaviour
    {
        private AgsClient client;
        // Bumped by Clear, so a response from an older request cannot create a profile or set a name.
        private int request;

        public ProfileState State { get; private set; }
        public string DisplayName { get; private set; } = "";
        /// <summary>The picture's address, or empty when the account has none.</summary>
        public string AvatarUrl { get; private set; } = "";
        public event Action Changed;

        public virtual void Initialize(AgsClient sharedClient) => client = sharedClient;

        public virtual void Load()
        {
            if (State == ProfileState.Loading || State == ProfileState.Ready)
                return;
            int current = ++request;
            SetState(ProfileState.Loading);
            try
            {
                string playerId = client.Api.session.UserId;
                var profiles = client.Api.GetUserProfiles();
                profiles.GetUserProfile(result =>
                {
                    if (current != request)
                        return;
                    if (result.IsError && result.Error.Code == ErrorCode.UserProfileNotFoundException)
                        profiles.CreateUserProfile(NewProfile(), created => OnProfileReady(current, playerId, !created.IsError));
                    else
                        OnProfileReady(current, playerId, !result.IsError);
                });
            }
            catch (Exception)
            {
                Complete(current, false);
            }
        }

        /// <summary>Re-reads the display name and avatar. The current ones stay visible meanwhile, and if the read fails.</summary>
        public virtual void Refresh()
        {
            if (State != ProfileState.Ready)
            {
                Load();
                return;
            }
            int current = request;
            try
            {
                ReadIdentity(client.Api.session.UserId, (name, avatar) => ApplyRefresh(current, name, avatar));
            }
            catch (Exception) { }
        }

        private void ApplyRefresh(int current, string name, string avatar)
        {
            if (current != request || name == null || (name == DisplayName && avatar == AvatarUrl))
                return;
            AvatarUrl = avatar;
            SetState(ProfileState.Ready, name);
        }

        public virtual void Clear()
        {
            request++;
            DisplayName = AvatarUrl = "";
            SetState(ProfileState.NotLoaded);
        }

        protected void SetState(ProfileState state, string displayName = null)
        {
            State = state;
            if (displayName != null)
                DisplayName = displayName;
            Changed?.Invoke();
        }

        private static CreateUserProfileRequest NewProfile() => new CreateUserProfileRequest
        {
            language = CultureInfo.CurrentCulture.TwoLetterISOLanguageName,
            timeZone = LocalTimeZone()
        };

        private static string LocalTimeZone()
        {
            var offset = TimeZoneInfo.Local.GetUtcOffset(DateTime.UtcNow);
            return offset == TimeSpan.Zero ? "UTC" : (offset < TimeSpan.Zero ? "-" : "+") + offset.ToString(@"hh\:mm");
        }

        private void OnProfileReady(int current, string playerId, bool ok)
        {
            if (current != request)
                return;
            if (!ok)
            {
                Complete(current, false);
                return;
            }
            try
            {
                ReadIdentity(playerId, (name, avatar) =>
                {
                    if (current != request)
                        return;
                    if (name != null)
                    {
                        DisplayName = name;
                        AvatarUrl = avatar;
                    }
                    Complete(current, name != null);
                });
            }
            catch (Exception)
            {
                Complete(current, false);
            }
        }

        /// <summary>Calls back with the name and avatar address to show. The name is null when they could not be read.</summary>
        private void ReadIdentity(string playerId, Action<string, string> done) =>
            client.Api.GetUser().GetUserOtherPlatformBasicPublicInfo("ACCELBYTE", new[] { playerId }, result =>
            {
                var identity = result.IsError ? null : Array.Find(result.Value?.Data ?? Array.Empty<AccountUserPlatformData>(), p => p.UserId == playerId);
                done(identity == null ? null : FirstNonEmpty(identity.DisplayName, identity.UniqueDisplayName, "Byte Pop player"),
                    identity?.AvatarUrl ?? "");
            });

        private static string FirstNonEmpty(params string[] values) => Array.Find(values, v => !string.IsNullOrWhiteSpace(v));

        private void Complete(int current, bool success)
        {
            if (current == request)
                SetState(success ? ProfileState.Ready : ProfileState.Failed);
        }
    }
}
