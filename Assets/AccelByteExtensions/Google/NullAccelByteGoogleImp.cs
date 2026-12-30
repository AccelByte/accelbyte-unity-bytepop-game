// Copyright (c) 2025 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager

using AccelByte.Models;

namespace AccelByte.ThirdParties.Google
{
    internal class NullAccelByteGoogleImp : IAccelByteGoogle
    {
        public AccelByteResult<GoogleSignInResult, Core.Error> GetGoogleIdToken(GetGoogleIdTokenOptionalParameters optionalParams = null)
        {
            var result = new Models.AccelByteResult<GoogleSignInResult, Core.Error>();
            result.Reject(new Core.Error(Core.ErrorCode.NotImplemented, "AccelByte Google Extension is only available for Android Package."));
            return result;
        }

        public AccelByteResult<GoogleSignInResult, Core.Error> GetSignInWithGoogle(GetSignInWithGoogleOptionalParameters optionalParams = null)
        {
            var result = new Models.AccelByteResult<GoogleSignInResult, Core.Error>();
            result.Reject(new Core.Error(Core.ErrorCode.NotImplemented, "AccelByte Google Extension is only available for Android Package."));
            return result;
        }

        public AccelByteResult<Core.Error> SignOut()
        {
            var result = new Models.AccelByteResult<Core.Error>();
            result.Reject(new Core.Error(Core.ErrorCode.NotImplemented, "AccelByte Google Extension is only available for Android Package."));
            return result;
        }
    }
}