// Copyright (c) 2025 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager

namespace AccelByte.ThirdParties.Google
{
    public class AccelByteGoogle
    {
        private IAccelByteGoogle implementation;
        
        public AccelByteGoogle()
        {
            string webClientId = Core.AccelByteSDK.GetClientOAuthConfig().GoogleWebClientId;
#if UNITY_ANDROID && !UNITY_EDITOR
            implementation = new AccelByteGoogleImp(webClientId);
#else
            implementation = new NullAccelByteGoogleImp();
#endif
        }
        
        /// <summary>
        /// Sign in with Google using Credential Manager's bottom sheet UI and retrieve google user id token.
        /// You could also request for offline access and additional scopes specified on the optional parameters.
        /// </summary>
        public virtual Models.AccelByteResult<GoogleSignInResult, Core.Error> GetGoogleIdToken(GetGoogleIdTokenOptionalParameters optionalParams = null)
        {
            return implementation.GetGoogleIdToken(optionalParams);
        }

        /// <summary>
        /// Sign in with Google button UI and retrieve google user id token.
        /// You could also request for offline access and additional scopes specified on the optional parameters.
        /// </summary>
        public virtual Models.AccelByteResult<GoogleSignInResult, Core.Error> GetSignInWithGoogle(GetSignInWithGoogleOptionalParameters optionalParams = null)
        {
            return implementation.GetSignInWithGoogle(optionalParams);
        }

        /// <summary>
        /// Sign out google user account.
        /// </summary>
        public virtual Models.AccelByteResult<Core.Error> SignOut()
        {
            return implementation.SignOut();
        }
    }
}