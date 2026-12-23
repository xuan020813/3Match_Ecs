using System;

namespace Match3.Ecs
{
    /// <summary>
    /// 实体只是一个编号。同一局里编号只增不减、不重复使用，所以事件记录里的同一个编号永远指同一个东西。
    /// </summary>
    public readonly struct Entity : IEquatable<Entity>
    {
        public static readonly Entity None = default;

        public readonly int Id;
        internal Entity(int id) { Id = id; }

        public bool IsNone => Id == 0;

        public bool Equals(Entity other) => Id == other.Id;
        public override bool Equals(object obj) => obj is Entity other && Equals(other);
        public override int GetHashCode() => Id;
        public override string ToString() => IsNone ? "无" : "#" + Id;
        public static bool operator ==(Entity a, Entity b) => a.Id == b.Id;
        public static bool operator !=(Entity a, Entity b) => a.Id != b.Id;
    }
}
