// Copyright (c) 2025 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager

using AccelByte.Models;

namespace AccelByte.ThirdParties.Google
{
    public interface IAccelByteGoogle
    {
        public AccelByteResult<GoogleSignInResult, Core.Error> GetGoogleIdToken(GetGoogleIdTokenOptionalParameters optionalParams = null);

        public AccelByteResult<GoogleSignInResult, Core.Error> GetSignInWithGoogle(GetSignInWithGoogleOptionalParameters optionalParams = null);

        public AccelByteResult<Core.Error> SignOut();
    }
}