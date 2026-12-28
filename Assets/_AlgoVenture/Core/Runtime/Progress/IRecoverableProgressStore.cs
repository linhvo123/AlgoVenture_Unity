using System;

namespace AlgoVenture.Core
{
    public interface IRecoverableProgressStore : IProgressStore
    {
        bool SaveReset { get; }
        void RecordRetirement(Guid trial);
    }
}
