using System;

namespace StealDeal.Services.Store.Application.Exceptions
{
    public class DuplicateProcessedMessageException : Exception
    {
        public DuplicateProcessedMessageException(string message, Exception? innerException = null)
            : base(message, innerException)
        {
        }
    }
}
