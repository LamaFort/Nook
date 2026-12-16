// Ответственность: получение профиля поверхности в точке контакта.
// SPEC: §5, §14
using UnityEngine;

namespace Nook
{
    /// <summary>Публичный контракт поставщика поверхности.</summary>
    public interface ISurfaceProvider
    {
        /// <summary>Профиль опоры.</summary>
        SurfaceProfile Profile { get; }
    }

    /// <summary>Связывает коллайдер опоры с параметрами материала.</summary>
    public sealed class SurfaceSystem : MonoBehaviour, ISurfaceProvider
    {
        [SerializeField] private SurfaceProfile profile;
        /// <summary>Профиль поверхности.</summary>
        public SurfaceProfile Profile => profile;
        /// <summary>Назначает профиль при подготовке сцены.</summary>
        public void Configure(SurfaceProfile value) => profile = value;
    }
}
