// Copyright (c) 2024 AccelByte Inc. All Rights Reserved.
// This is licensed software from AccelByte Inc, for limitations
// and restrictions contact your company contract manager.

using AccelByte.Core;
using AppleAuth.Interfaces;

namespace AccelByte.ThirdParties.Apple
{
    public class AccelByteAppleError : AccelByte.Core.Error
    {
        public AccelByteAppleErrorImpl GetAppleError => appleErrorImpl;
        AccelByteAppleErrorImpl appleErrorImpl;

        public AccelByteAppleError(ErrorCode code, string message = null, object messageVariables = null, Error innerError = null) 
            : base(code, message, messageVariables, innerError)
        {
        }

        public AccelByteAppleError(ErrorCode code, IAppleError appleErrorResult, string message = null, object messageVariables = null, Error innerError = null) 
            : base(code, message, messageVariables, innerError)
        {
            appleErrorImpl = new AccelByteAppleErrorImpl(appleErrorResult);
        }
    }
}