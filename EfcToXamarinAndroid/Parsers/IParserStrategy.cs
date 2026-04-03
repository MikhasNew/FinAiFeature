using System.Collections.Generic;
using System.Threading.Tasks;
using EfcToXamarinAndroid.Core.Configs.ManagerCore;

namespace EfcToXamarinAndroid.Core.Parsers
{
    public interface IParserStrategy<in TInput>
    {
        Task<List<DataItem>> ParseAsync(TInput input, List<BankConfiguration> bankConfigurations);
    }
}
