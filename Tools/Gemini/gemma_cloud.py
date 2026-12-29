"""One text-only Gemma 26B provider for the University AURA relay."""

from contextlib import closing
from datetime import datetime, timezone
from email.utils import parsedate_to_datetime
import http.client
import json
import math
import re

from aura_router import ProviderError
from gemini_text import complete_text


MODEL = "gemma-4-26b-a4b-it"
HOST = "generativelanguage.googleapis.com"
OUTPUT_LIMIT = 512
KEY_FORMAT = re.compile(r"(?:AIza[A-Za-z0-9_-]{35}|AQ\.[A-Za-z0-9_-]{40,})\Z")


def retry_delay(header, payload):
    waits = [0]
    if header:
        if header.isdecimal():
            waits.append(int(header))
        else:
            try:
                date = parsedate_to_datetime(header)
                if date.tzinfo is not None:
                    waits.append(math.ceil((date - datetime.now(timezone.utc)).total_seconds()))
            except (TypeError, ValueError, OverflowError):
                pass
    if isinstance(payload, dict) and isinstance(payload.get("error"), dict):
        for item in payload["error"].get("details", []):
            if not isinstance(item, dict):
                continue
            delay = item.get("retryDelay", "")
            if isinstance(delay, str) and re.fullmatch(r"[0-9]{1,8}(?:\.[0-9]+)?s", delay):
                waits.append(math.ceil(float(delay[:-1])))
    return max(waits)


class Gemma26B:
    model = MODEL

    def __init__(self, key, *, connect=http.client.HTTPSConnection, timeout=14):
        if not KEY_FORMAT.fullmatch(key):
            raise ValueError("Invalid Gemma credential format")
        self.key = key
        self.connect = connect
        self.timeout = timeout

    def __call__(self, question):
        return self.with_deadline(None, question)

    def with_deadline(self, deadline, question):
        body = {
            "contents": [{"role": "user", "parts": [{
                "text": "Bạn là trợ giảng AURA cho sinh viên đại học. "
                        "Trả lời ngắn gọn bằng tiếng Việt, đúng chủ đề và ghi rõ nếu thiếu dữ kiện. "
                        "Chỉ giải thích kiến thức. Câu hỏi: " + question,
            }]}],
            "generationConfig": {
                "maxOutputTokens": OUTPUT_LIMIT, "temperature": 0.2,
                "thinkingConfig": {"thinkingLevel": "minimal"},
            },
        }
        timeout = deadline.remaining(self.timeout) if deadline else self.timeout
        with closing(self.connect(HOST, timeout=timeout)) as connection:
            connection.request("POST", "/v1beta/models/" + MODEL + ":generateContent",
                               json.dumps(body, ensure_ascii=False).encode("utf-8"),
                               {"Content-Type": "application/json", "x-goog-api-key": self.key})
            if deadline and connection.sock is not None:
                deadline.watch(connection.sock)
                connection.sock.settimeout(deadline.remaining(self.timeout))
            response = connection.getresponse()
            if deadline:
                deadline.remaining(self.timeout)
            data = response.read(65537)
            if response.status != 200:
                details = None
                try:
                    if len(data) <= 65536:
                        details = json.loads(data)
                except (ValueError, RecursionError):
                    pass
                raise ProviderError(response.status, retry_delay(response.getheader("Retry-After"), details))
            if len(data) > 65536:
                return None
            return complete_text(json.loads(data))
