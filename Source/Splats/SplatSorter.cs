using System;
using System.Collections.Generic;
using Godot;
using Renderite.Godot.Source.Helpers;

namespace Renderite.Godot.Source.Splats;

/// <summary>
/// Sorts pairs of a 30 bit key and a value on the graphics card: a radix sort with 5 passes of 6 bits, from the lowest to the
/// highest. The time only depends on the number of elements, unlike the bitonic sort in unity, so there's no need to spread
/// it over several frames
/// </summary>
public class SplatSorter
{
    private const int Passes = 5;
    private const int BitsPerPass = 6;
    private const int BlockSize = 1024; //also in the shaders
    private const int SumSize = 256;

    private static readonly Lazy<(Rid shader, Rid pipeline)> Count = new(() => SplatShaders.LoadCompute("SplatSortCount"));
    private static readonly Lazy<(Rid shader, Rid pipeline)> Sum = new(() => SplatShaders.LoadCompute("SplatSortSum"));
    private static readonly Lazy<(Rid shader, Rid pipeline)> Move = new(() => SplatShaders.LoadCompute("SplatSortMove"));
    public static void LoadShaders() => _ = (Count.Value, Sum.Value, Move.Value);

    private readonly Rid _counts;
    //to the other buffer and back
    private readonly Rid[] _countSets = new Rid[2];
    private readonly Rid[] _moveSets = new Rid[2];
    private readonly Rid _sumSet;
    private readonly Rid _source, _result;

    /// <summary>
    /// Fill this before sorting. It has two uint for each element, the key and the value
    /// </summary>
    public Rid Source => _source;
    /// <summary>
    /// In the same format
    /// </summary>
    public Rid Result => _result;

    public SplatSorter(int capacity)
    {
        var device = SplatShaders.Device;
        _source = SplatShaders.CreateBuffer(capacity * 8L);
        _result = SplatShaders.CreateBuffer(capacity * 8L);
        var total = 0L;
        foreach (var (first, size) in GetLevels(capacity)) total = first + size;
        _counts = SplatShaders.CreateBuffer((total + 1) * sizeof(uint));
        for (var i = 0; i < 2; i++)
        {
            RDUniform[] uniforms = [SplatShaders.Uniform(0, i == 0 ? _source : _result), SplatShaders.Uniform(1, i == 0 ? _result : _source), SplatShaders.Uniform(2, _counts)];
            _countSets[i] = device.CreateUniformSet([.. uniforms], Count.Value.shader, 0);
            _moveSets[i] = device.CreateUniformSet([.. uniforms], Move.Value.shader, 0);
        }
        _sumSet = device.CreateUniformSet([SplatShaders.Uniform(2, _counts)], Sum.Value.shader, 0);
    }

    /// <summary>
    /// Where the counts are in their buffer, then the sums of 256 of them, the sums of those and so on
    /// </summary>
    private static List<(long first, long size)> GetLevels(int count)
    {
        var levels = new List<(long first, long size)>();
        var first = 0L;
        for (var size = (long)SplatShaders.Groups(count, BlockSize) << BitsPerPass;; size = SplatShaders.Groups(size, SumSize))
        {
            levels.Add((first, size));
            if (size <= SumSize) return levels;
            first += size;
        }
    }

    public void Sort(long list, int count)
    {
        var device = SplatShaders.Device;
        var blocks = SplatShaders.Groups(count, BlockSize);
        var levels = GetLevels(count);
        for (var pass = 0; pass < Passes; pass++)
        {
            ReadOnlySpan<uint> constants = [(uint)count, blocks, (uint)(pass * BitsPerPass), 0];
            Dispatch(Count.Value.pipeline, _countSets[pass % 2], constants, blocks);
            for (var i = 0; i < levels.Count - 1; i++) DispatchSum(i, 0);
            for (var i = levels.Count - 1; i >= 0; i--) DispatchSum(i, i == levels.Count - 1 ? 2u : 1u);
            Dispatch(Move.Value.pipeline, _moveSets[pass % 2], constants, blocks);
        }
        return;

        void DispatchSum(int level, uint mode) => Dispatch(Sum.Value.pipeline, _sumSet,
            [(uint)levels[level].first, (uint)levels[level].size, mode == 2 ? 0 : (uint)levels[level + 1].first, mode], SplatShaders.Groups(levels[level].size, SumSize));
        void Dispatch(Rid pipeline, Rid set, ReadOnlySpan<uint> constants, uint groups)
        {
            device.ComputeListBindComputePipeline(list, pipeline);
            device.ComputeListBindUniformSet(list, set, 0);
            SplatShaders.PushConstants(list, constants);
            device.ComputeListDispatch(list, groups, 1, 1);
            device.ComputeListAddBarrier(list);
        }
    }

    public void Free()
    {
        //uniform sets are freed with their buffers
        foreach (var buffer in (Rid[])[_source, _result, _counts]) SplatShaders.Device.FreeRid(buffer);
    }
}
