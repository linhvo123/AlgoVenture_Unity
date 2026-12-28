
namespace AlgoVenture.Core
{
    public interface IProgressStore
    {
        ProgressSnapshot Load();
        void Save(ProgressSnapshot snapshot);
    }
}
