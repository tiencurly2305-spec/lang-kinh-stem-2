import unittest
from measure import summarize,FIELDS

def frame(**kw):
    r=dict.fromkeys(FIELDS,'')
    r.update(source_sha='a'*40,apk_sha256='b'*64,device='fixture',arcore='off',source='rgb',eye='left',
             width_px='200',height_px='100',rotation_deg='0',time_ms='0',edge_top_px='8',edge_left_px='10',
             edge_right_px='0',edge_bottom_px='0',pose_valid='0',anchor_valid='0')
    return dict(r,**kw)

class Tests(unittest.TestCase):
    def test_isolation(self):
        a,b=summarize([frame(),frame(eye='right',edge_top_px='0')])
        self.assertEqual((a['max_edge_percent'],b['max_edge_percent']),(8,5))
        self.assertIsNone(a['anchor_p95_px'])
    def test_point(self):
        g,=summarize([frame(source='marker',apk_sha256='',pose_valid='1',anchor_valid='1',
                            ref_x_px='1',ref_y_px='1',anchor_x_px='4',anchor_y_px='5')])
        self.assertEqual(g['anchor_p95_px'],5)
    def test_empty_or_invalid(self):
        for sample in ([],[frame(),frame()],[frame(anchor_valid='1')],[frame(edge_left_px='201')],
                       [frame(eye='unknown')],[frame(apk_sha256='')],[frame(ref_y_px='1')]):
            with self.assertRaises(ValueError):
                summarize(sample)

if __name__=='__main__':unittest.main()
