// Copyright (c) 2025 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.
namespace AccelByte.ThirdParties.Google
{
    public class GoogleSignInResult
    {
        public readonly string DisplayName;
        public readonly string FamilyName;
        public readonly string GivenName;
        public readonly string Id;
        public readonly string IdToken;
        public readonly string PhoneNumber;
        public readonly string ProfilePictureUri;
        public readonly string ServerAuthCode;
        
// This conversion is used only by AccelByteGoogleImp's Android player implementation.
// Do not require the package's internal native result type during Editor compilation.
#if UNITY_ANDROID && !UNITY_EDITOR
        public static GoogleSignInResult Convert(GoogleSignInResultInternal result)
        {
            if (result == null)
            {
                return null;
            }
            
            GoogleSignInResult googleSignInResult = new GoogleSignInResult(
                result.DisplayName,
                result.FamilyName,
                result.GivenName,
                result.Id,
                result.IdToken,
                result.PhoneNumber,
                result.ProfilePictureUri,
                result.ServerAuthCode
            );
            
            return googleSignInResult;
        }
        
#endif
        public GoogleSignInResult(string displayName, string familyName, string givenName, string id, string idToken, string phoneNumber, string profilePictureUri, string serverAuthCode)
        {
            DisplayName = displayName;
            FamilyName = familyName;
            GivenName = givenName;
            Id = id;
            IdToken = idToken;
            PhoneNumber = phoneNumber;
            ProfilePictureUri = profilePictureUri;
            ServerAuthCode = serverAuthCode;
        }
    }

    public class GetGoogleIdTokenOptionalParameters
    {
        /// <summary>
        /// Automatic sign in for returning users. Only possible when the following criteria are met:
        /// <para> There is a single credential matching the request, 
        /// which can be a Google Account or a password, 
        /// and this credential matches the default account on the Android-powered device.</para> 
        /// <para> The user has not explicitly signed out.</para> 
        /// <para>The user hasn't disabled automatic sign-in in their Google Account settings.</para> 
        /// </summary>
        public bool? AutoSelectEnabled;
        /// <summary>
        /// Only show accounts that have previously been used to sign in to the application.
        /// </summary>
        public bool? FilterByAuthorizedAccounts;
        /// <summary>
        /// Specifies that offline access is requested.
        /// </summary>
        public bool? RequestServerAuthCode;
#if !UNITY_2023_1_OR_NEWER
        /// <summary>
        /// Sets the list of OAuth 2.0 scopes that the application is requesting.
        /// </summary>
        public string[] Scopes;
#endif
    }

    public class GetSignInWithGoogleOptionalParameters
    {
        /// <summary>
        /// Specifies that offline access is requested.
        /// </summary>
        public bool? RequestServerAuthCode;
#if !UNITY_2023_1_OR_NEWER
        /// <summary>
        /// Sets the list of OAuth 2.0 scopes that the application is requesting.
        /// </summary>
        public string[] Scopes;
#endif
    }
}
