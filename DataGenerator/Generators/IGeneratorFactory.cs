using Akov.DataGenerator.Core;

namespace Akov.DataGenerator.Generators;

public interface IGeneratorFactory
{
    GeneratorBase Get(Property property);
}
