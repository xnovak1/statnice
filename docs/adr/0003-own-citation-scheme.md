# Own `[n]` citation scheme instead of provider citations

Because the chat model is configurable (ADR-0001), citations cannot rely on any one provider's citation feature. Retrieved chunks are placed in the prompt numbered `[1]…[n]`, the model cites them as `[n]`, and the backend maps each number to the document, page and highlight coordinates of that chunk, dropping any number that was not in the prompt. This enforces in code that citations only point to retrieved passages (F4), at the cost of depending on the model following the citation instruction.
