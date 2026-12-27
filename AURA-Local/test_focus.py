"""In-memory regressions for focus changes on the legacy /unity poll."""
import unittest
import server

class FocusTests(unittest.TestCase):
    def setUp(self):
        server.pending = None
        server.last = -1000
        server.status = ''
        self.poll('A')
        self.request = server.process('/cmd',dict(command='rotate',topic=5,execute=False))['proposal']

    def poll(self,focus,ack=''):
        return server.process('/unity',dict(scene='biology',topic=5,focus=focus,ack=ack))

    def confirm(self):
        server.process('/cmd',dict(confirm=self.request,approved=True,execute=False))

    def test_before_confirmation(self):
        self.poll('B')
        with self.assertRaises(ValueError):
            self.confirm()

    def test_after_confirmation(self):
        self.confirm()
        self.assertEqual(self.poll('B'),{})
        self.assertEqual(self.poll('A'),{})

    def test_return_to_a(self):
        self.poll('B')
        self.poll('A')
        with self.assertRaises(ValueError):
            self.confirm()

    def test_ack_after_execution_may_change_focus(self):
        self.confirm()
        self.assertEqual(self.poll('A')['command'],'rotate')
        self.assertEqual(self.poll('B',self.request+':ok'),{})
        self.assertIsNone(server.pending)
        self.assertEqual(server.status,'Unity đã thực hiện.')

if __name__=='__main__':unittest.main()
