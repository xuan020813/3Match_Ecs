using Match3.Ecs;

namespace Match3.Game
{
    /// <summary>每一颗棋子自己的样子，同一种棋子也可以不一样。None 是没有指定，或者这种棋子没有这一项。</summary>
    public readonly struct Traits
    {
        public Traits(Colors color = Colors.None, Axes axis = Axes.None) { Color = color; Axis = axis; }

        public readonly Colors Color;
        public readonly Axes Axis;

        public static implicit operator Traits(Colors color) => new Traits(color);
        public static implicit operator Traits(Axes axis) => new Traits(axis: axis);

        /// <summary>这一颗现在的样子。</summary>
        public static Traits Of(World world, Entity entity)
        {
            world.TryGet(entity, out PieceColor color);
            world.TryGet(entity, out PieceAxis axis);
            return new Traits(color.Value, axis.Value);
        }

        /// <summary>这种棋子能不能是这个样子。没有指定的不管。</summary>
        public bool Suits(PieceDef piece)
        {
            piece.Components.TryGet(out PieceColor color);
            piece.Components.TryGet(out PieceAxis axis);
            return (Color & ~color.Options) == 0 && (Axis & ~axis.Options) == 0;
        }

        /// <summary>变成 <paramref name="piece"/> 以后沿用哪些。它没有这一项，或者不能是这个样子，就是 None。</summary>
        internal Traits For(PieceDef piece)
        {
            piece.Components.TryGet(out PieceColor color);
            piece.Components.TryGet(out PieceAxis axis);
            return new Traits(Color & color.Options, Axis & axis.Options);
        }

        /// <summary>指定了的都写给这个棋子。它要有对应的组件。</summary>
        internal void Write(World world, Entity entity)
        {
            if (Color != Colors.None) world.Get<PieceColor>(entity).Value = Color;
            if (Axis != Axes.None) world.Get<PieceAxis>(entity).Value = Axis;
        }

        public override string ToString() => (Color == Colors.None ? "" : Color.ToString()) + (Axis == Axes.None ? "" : Axis.ToString());
    }
}
