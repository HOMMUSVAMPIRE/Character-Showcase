using System.Runtime.CompilerServices;

// The ivy's tests shorten how long a camera's leaf lists wait before shrinking (IvyField.ShrinkAfter), so
// they needn't wait it out in real time.
[assembly: InternalsVisibleTo("MeridianMotion.Showcase.Tests.Grass")]
