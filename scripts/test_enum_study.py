"""Pair-level inference regression checks; no timing or .NET processes."""
import importlib.util
from pathlib import Path
import unittest

spec = importlib.util.spec_from_file_location('enum_study', Path(__file__).with_name('enum-study.py'))
study = importlib.util.module_from_spec(spec)
spec.loader.exec_module(study)


class PairedInferenceTests(unittest.TestCase):
    def test_constant_pair_ratio_has_zero_width_for_both_registered_sample_sizes(self):
        for count in (4, 10):
            result = study.interval([0.9] * count)
            self.assertAlmostEqual(result['geomean_ratio'], 0.9)
            self.assertAlmostEqual(result['lower95'], 0.9)
            self.assertAlmostEqual(result['upper95'], 0.9)
            self.assertEqual(result['df'], count - 1)

    def test_reciprocal_pair_ratios_center_at_one_without_becoming_arithmetic_mean(self):
        result = study.interval([0.5, 2, 0.5, 2])
        self.assertAlmostEqual(result['geomean_ratio'], 1)
        self.assertAlmostEqual(result['lower95'] * result['upper95'], 1)
        self.assertLess(result['lower95'], 0.97)
        self.assertGreater(result['upper95'], 1.03)

    def test_nonzero_variance_uses_sample_sd_and_process_pair_count(self):
        import math
        values = [math.exp(-0.01), math.exp(0.01)] * 2
        result = study.interval(values)
        expected_margin = 3.182446305284263 * 0.01 / math.sqrt(3)
        self.assertAlmostEqual(result['geomean_ratio'], 1)
        self.assertAlmostEqual(math.log(result['upper95']), expected_margin)
        self.assertAlmostEqual(math.log(result['lower95']), -expected_margin)

    def test_rejects_iteration_counts_and_nonpositive_or_nonfinite_ratios(self):
        for values in ([1] * 15, [1] * 3, [0, 1, 1, 1], [float('nan')] * 4):
            with self.assertRaises(ValueError):
                study.interval(values)

    def test_orders_are_balanced_and_repeatable(self):
        for count in (4, 10):
            orders = study.sequence(count)
            self.assertEqual(orders, study.sequence(count))
            self.assertEqual(sum(pair['order'] == ['A', 'B'] for pair in orders), count // 2)
            self.assertEqual([pair['pair'] for pair in orders], list(range(1, count + 1)))


if __name__ == '__main__':
    unittest.main()
