import importlib.util
import json
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
spec = importlib.util.spec_from_file_location('schema_generator', ROOT / 'tools/gen-schema-options.py')
generator = importlib.util.module_from_spec(spec)
spec.loader.exec_module(generator)

class SyncOptionTests(unittest.TestCase):
    def test_autosync_preserves_numeric_factor_and_default(self):
        schema = json.loads(generator.SCHEMA.read_text(encoding='utf-8-sig'))
        entry = next(row for row in schema if row['name'] == 'autosync')
        kind, meta = generator.classify(entry)
        self.assertEqual(kind, 'int', 'autosync is a numeric smoothing factor, never a yes/no toggle')
        self.assertEqual(meta['default'], 0)
        self.assertEqual(meta['min'], 0)
        self.assertEqual(meta['max'], 10000)
        rows, _ = generator.load_generated()
        source = generator.gen_appsettings(rows)
        self.assertIn('public int Mpv_autosync', source)
        self.assertIn('GetValue(nameof(Mpv_autosync), 0)', source)

if __name__ == '__main__':
    unittest.main()
