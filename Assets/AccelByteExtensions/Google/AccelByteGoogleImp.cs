// Copyright (c) 2025 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager

using AccelByte.Models;

namespace AccelByte.ThirdParties.Google
{
#if !UNITY_EDITOR && UNITY_ANDROID
    internal class AccelByteGoogleImp : IAccelByteGoogle
    {
        AccelByteGoogleSignInImp implementation;
        
        public AccelByteGoogleImp(string webClientId)
        {
            implementation = new AccelByteGoogleSignInImp(webClientId);
        }
        
        public AccelByteResult<GoogleSignInResult, Core.Error> GetGoogleIdToken(GetGoogleIdTokenOptionalParameters optionalParams = null)
        {
            GetGoogleIdTokenOptionalParametersInternal optionalParametersInternal = null;
            if (optionalParams != null)
            {
                optionalParametersInternal = new GetGoogleIdTokenOptionalParametersInternal()
                {
#if !UNITY_2023_1_OR_NEWER
                    Scopes = optionalParams.Scopes,
#endif
                    AutoSelectEnabled = optionalParams.AutoSelectEnabled,
                    FilterByAuthorizedAccounts = optionalParams.FilterByAuthorizedAccounts,
                    RequestServerAuthCode = optionalParams.RequestServerAuthCode
                };
            }
            var result = implementation.GetGoogleIdToken(optionalParametersInternal);
            var retval = new AccelByteResult<GoogleSignInResult, Core.Error>();
            result.OnSuccess(signInResult =>
            {
                retval.Resolve(GoogleSignInResult.Convert(signInResult));
            });
            result.OnFailed(error =>
            {
                retval.Reject(error);
            });
            return retval;
        }

        public AccelByteResult<GoogleSignInResult, Core.Error> GetSignInWithGoogle(GetSignInWithGoogleOptionalParameters optionalParams = null)
        {
            GetSignInWithGoogleOptionalParametersInternal optionalParametersInternal = null;
            if (optionalParams != null)
            {
                optionalParametersInternal = new GetSignInWithGoogleOptionalParametersInternal()
                {
#if !UNITY_2023_1_OR_NEWER
                    Scopes = optionalParams.Scopes,
#endif
                    RequestServerAuthCode = optionalParams.RequestServerAuthCode
                };
            }
            
            var result = implementation.GetSignInWithGoogle(optionalParametersInternal);
            var retval = new AccelByteResult<GoogleSignInResult, Core.Error>();
            result.OnSuccess(signInResult =>
            {
                retval.Resolve(GoogleSignInResult.Convert(signInResult));
            });
            result.OnFailed(error =>
            {
                retval.Reject(error);
            });
            return retval;
        }

        public AccelByteResult<Core.Error> SignOut()
        {
            var result = implementation.SignOut();
            var retval = new AccelByteResult<Core.Error>();
            result.OnSuccess(() =>
            {
                retval.Resolve();
            });
            result.OnFailed(error =>
            {
                retval.Reject(error);
            });
            return retval;
        }
    }
#endif
}