using System;

namespace ImasKoreanPatcher
{
    // 게임 파일 내용이 패처가 예상한 원본과 다를 때 쓰는 예외.
    // 화면에는 "원본 게임이 아닙니다."로 안내하고, 자세한 이유는 메시지로 함께 보여 준다.
    internal sealed class GameDataException : Exception
    {
        public GameDataException(string message)
            : base(message)
        {
        }

        public GameDataException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
